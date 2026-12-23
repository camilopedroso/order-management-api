using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Application.Common.Exceptions;
using OrderManagement.Application.Orders;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;
using OrderManagement.Infrastructure.Outbox;
using OrderManagement.Tests.Shared;

namespace OrderManagement.Infrastructure.IntegrationTests.Persistence;

[Collection(ContainersCollection.Name)]
public class OrderPersistenceTests(SqlServerFixture sqlServer)
    : IAsyncLifetime
{
    private readonly TestDatabase _database = new(sqlServer);

    public async Task InitializeAsync()
    {
        await _database.CreateAsync();
        await _database.AddProductAsync("TEST-001", 50.00m, stock: 10);
        await _database.AddProductAsync("TEST-002", 25.00m, stock: 5);
    }

    public Task DisposeAsync()
    {
        Task deleted = _database.DeleteAsync();
        return deleted;
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task Placing_Should_Save_The_Order_Stock_And_Message()
    {
        // Act: the client sends TEST-002 first, in lower case.
        OrderId id = await _database.PlaceAsync(
            "key-1",
            new RequestedItem("test-002", 1),
            new RequestedItem("TEST-001", 2));

        // Assert: the order, with its lines in the order sent.
        await using TestScope scope = _database.CreateScope();
        OrderDto? order = await scope.Queries.GetByIdAsync(id, default);
        order.Should().NotBeNull();
        order!.Id.Should().Be("ORD-10001");
        order.Status.Should().Be("Pending");
        order.TotalAmount.Should().Be(125.00m);
        order.CreatedAt.Should().Be(TestDatabase.Now);
        List<string> productIds =
            [.. order.Items.Select(orderItem => orderItem.ProductId)];
        productIds.Should().Equal("TEST-002", "TEST-001");

        // The stock reserved in the same transaction.
        (await _database.StockOfAsync("TEST-001")).Should().Be(8);
        (await _database.StockOfAsync("TEST-002")).Should().Be(4);

        // The message for the payment service, waiting in the outbox.
        OutboxMessage message =
            await scope.Context.OutboxMessages.SingleAsync();
        message.Type.Should().Be("OrderCreated");
        message.ProcessedAt.Should().BeNull();
        using JsonDocument content = JsonDocument.Parse(message.Content);
        JsonElement root = content.RootElement;
        root.GetProperty("orderId").GetString().Should().Be("ORD-10001");
        root.GetProperty("customerId").GetString()
            .Should().Be(TestDatabase.CustomerId);
        root.GetProperty("totalAmount").GetDecimal().Should().Be(125.00m);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task The_Ids_Should_Come_From_The_Sequence()
    {
        // Arrange
        await using TestScope scope = _database.CreateScope();

        // Act
        OrderId first = await scope.IdGenerator.NextAsync(default);
        OrderId second = await scope.IdGenerator.NextAsync(default);

        // Assert
        first.ToString().Should().Be("ORD-10001");
        second.ToString().Should().Be("ORD-10002");
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task The_Same_Key_Twice_Should_Break_The_Unique_Index()
    {
        // Arrange: the first request saved its order.
        await _database.PlaceAsync("key-1", new RequestedItem("TEST-001", 1));
        await using TestScope twin = _database.CreateScope();
        await twin.PlaceAsync(
            "key-1", [new RequestedItem("TEST-002", 1)], _database.Clock);

        // Act
        Func<Task> save = () => twin.UnitOfWork.SaveChangesAsync(default);

        // Assert: nothing of the second one was saved.
        await save.Should().ThrowAsync<UniqueConstraintViolationException>();
        (await _database.StockOfAsync("TEST-002")).Should().Be(5);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task Two_Orders_For_The_Same_Product_Should_Both_Save()
    {
        // Arrange: two requests read TEST-001 with 10 units, both reserve.
        await using TestScope first = _database.CreateScope();
        await using TestScope second = _database.CreateScope();
        await first.PlaceAsync(
            "key-1", [new RequestedItem("TEST-001", 2)], _database.Clock);
        await second.PlaceAsync(
            "key-2", [new RequestedItem("TEST-001", 3)], _database.Clock);

        // Act
        await first.UnitOfWork.SaveChangesAsync(default);
        await second.UnitOfWork.SaveChangesAsync(default);

        // Assert: both were subtracted, though the second one read the
        // stock before the first save.
        (await _database.StockOfAsync("TEST-001")).Should().Be(5);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task The_Last_Units_Should_Go_To_Only_One_Order()
    {
        // Arrange: each one takes 6 of the 10 units; TEST-002 has enough
        // for both.
        RequestedItem[] orderItems =
        [
            new RequestedItem("TEST-002", 1),
            new RequestedItem("TEST-001", 6)
        ];
        await using TestScope first = _database.CreateScope();
        await using TestScope second = _database.CreateScope();
        await first.PlaceAsync("key-1", orderItems, _database.Clock);
        await second.PlaceAsync("key-2", orderItems, _database.Clock);
        await first.UnitOfWork.SaveChangesAsync(default);

        // Act
        Func<Task> save = () => second.UnitOfWork.SaveChangesAsync(default);

        // Assert: nothing of the second one was saved, not even the order
        // and the message, which are written before the stock.
        await save.Should().ThrowAsync<ConcurrencyConflictException>();
        (await _database.StockOfAsync("TEST-001")).Should().Be(4);
        (await _database.StockOfAsync("TEST-002")).Should().Be(4);
        await using TestScope check = _database.CreateScope();
        (await check.Context.Orders.CountAsync()).Should().Be(1);
        (await check.Context.OutboxMessages.CountAsync()).Should().Be(1);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task Simultaneous_Orders_Should_Never_Oversell()
    {
        // Arrange: 20 orders for 10 units, all with the stock already read.
        // Half of them list the products in the opposite order, which could
        // cause a deadlock if the stock were updated in that order.
        await _database.AddProductAsync("TEST-003", 10.00m, stock: 100);
        List<TestScope> scopes = [];
        for (int index = 0; index < 20; index++)
        {
            RequestedItem scarce = new("TEST-001", 1);
            RequestedItem plentiful = new("TEST-003", 1);
            RequestedItem[] orderItems = index % 2 == 0
                ? [scarce, plentiful]
                : [plentiful, scarce];
            TestScope scope = _database.CreateScope();
            await scope.PlaceAsync($"key-{index}", orderItems, _database.Clock);
            scopes.Add(scope);
        }

        // Act: all of them save at once.
        List<Task<bool>> saves = [.. scopes.Select(TrySaveAsync)];
        bool[] saved = await Task.WhenAll(saves);

        // Assert: exactly the 10 that fit, and no unit lost or invented.
        saved.Count(wasSaved => wasSaved).Should().Be(10);
        (await _database.StockOfAsync("TEST-001")).Should().Be(0);
        (await _database.StockOfAsync("TEST-003")).Should().Be(90);
        foreach (TestScope scope in scopes)
        {
            await scope.DisposeAsync();
        }

        static async Task<bool> TrySaveAsync(TestScope scope)
        {
            try
            {
                await scope.UnitOfWork.SaveChangesAsync(default);
                return true;
            }
            catch (ConcurrencyConflictException)
            {
                return false;
            }
        }
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task A_Cancel_Should_Save_The_Status_The_Stock_And_A_Message()
    {
        // Arrange
        OrderId id = await _database.PlaceAsync(
            "key-1", new RequestedItem("TEST-001", 2));

        // Act: the steps of the cancel handler, in a new request.
        await using (TestScope scope = _database.CreateScope())
        {
            Order order = (await scope.Orders.GetByIdAsync(id, default))!;
            List<string> productIds =
                [.. order.Items.Select(orderItem => orderItem.ProductId)];
            IReadOnlyList<Product> products =
                await scope.Products.GetByIdsAsync(productIds, default);
            order.Cancel(products);
            await scope.UnitOfWork.SaveChangesAsync(default);
        }

        // Assert
        await using TestScope check = _database.CreateScope();
        OrderDto? saved = await check.Queries.GetByIdAsync(id, default);
        saved!.Status.Should().Be("Cancelled");
        (await _database.StockOfAsync("TEST-001")).Should().Be(10);
        List<string> types = await check.Context.OutboxMessages
            .OrderBy(message => message.OccurredAt)
            .Select(message => message.Type)
            .ToListAsync();
        types.Should().Equal("OrderCreated", "OrderCancelled");
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task Two_Changes_To_The_Same_Order_Should_Save_Only_The_First()
    {
        // Arrange: a cancel and a payment approval read the same Pending
        // order, so the domain accepts both changes.
        OrderId id = await _database.PlaceAsync(
            "key-1", new RequestedItem("TEST-001", 2));
        await using TestScope cancel = _database.CreateScope();
        await using TestScope approval = _database.CreateScope();
        Order toCancel = (await cancel.Orders.GetByIdAsync(id, default))!;
        Order toConfirm = (await approval.Orders.GetByIdAsync(id, default))!;
        IReadOnlyList<Product> products =
            await cancel.Products.GetByIdsAsync(["TEST-001"], default);
        toCancel.Cancel(products).IsError.Should().BeFalse();
        toConfirm.Confirm().IsError.Should().BeFalse();
        await cancel.UnitOfWork.SaveChangesAsync(default);

        // Act: the row version is no longer the one the approval read.
        Func<Task> save = () => approval.UnitOfWork.SaveChangesAsync(default);

        // Assert: nothing of the approval was saved, not even its message,
        // so the warehouse never ships a cancelled order.
        await save.Should().ThrowAsync<ConcurrencyConflictException>();
        await using TestScope check = _database.CreateScope();
        OrderDto? saved = await check.Queries.GetByIdAsync(id, default);
        saved!.Status.Should().Be("Cancelled");
        (await _database.StockOfAsync("TEST-001")).Should().Be(10);
        List<string> types = await check.Context.OutboxMessages
            .Select(message => message.Type)
            .ToListAsync();
        types.Should().BeEquivalentTo("OrderCreated", "OrderCancelled");
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task An_Order_Loaded_Twice_In_A_Request_Should_Be_One_Object()
    {
        // Arrange
        OrderId id = await _database.PlaceAsync(
            "key-1", new RequestedItem("TEST-001", 1));
        await using TestScope scope = _database.CreateScope();

        // Act
        Order? first = await scope.Orders.GetByIdAsync(id, default);
        Order? second = await scope.Orders.GetByIdAsync(id, default);

        // Assert
        second.Should().BeSameAs(first);
    }
}
