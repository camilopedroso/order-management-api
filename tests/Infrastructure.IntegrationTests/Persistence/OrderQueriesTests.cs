using FluentAssertions;
using OrderManagement.Application.Common.Paging;
using OrderManagement.Application.Orders;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Tests.Shared;

namespace OrderManagement.Infrastructure.IntegrationTests.Persistence;

[Collection(ContainersCollection.Name)]
public class OrderQueriesTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private readonly TestDatabase _database = new(sqlServer);

    public async Task InitializeAsync()
    {
        await _database.CreateAsync();
        await _database.AddProductAsync("TEST-001", 50.00m, stock: 100);
        await _database.AddProductAsync("TEST-002", 25.00m, stock: 100);
    }

    public Task DisposeAsync()
    {
        Task deleted = _database.DeleteAsync();
        return deleted;
    }

    [Fact]
    [Trait("Category", "Query")]
    public async Task A_Customer_Page_Should_Come_Newest_First()
    {
        // Arrange: three orders, one minute apart.
        await _database.PlaceAsync("key-1", new RequestedItem("TEST-001", 1));
        _database.Clock.Advance(TimeSpan.FromMinutes(1));
        await _database.PlaceAsync(
            "key-2",
            new RequestedItem("TEST-001", 1),
            new RequestedItem("TEST-002", 1));
        _database.Clock.Advance(TimeSpan.FromMinutes(1));
        await _database.PlaceAsync("key-3", new RequestedItem("TEST-002", 2));
        await using TestScope scope = _database.CreateScope();

        // Act
        PagedResult<OrderSummaryDto> page = await scope.Queries
            .GetCustomerPageAsync(TestDatabase.CustomerId, 1, 2, default);

        // Assert
        page.TotalCount.Should().Be(3);
        page.TotalPages.Should().Be(2);
        List<string> ids = [.. page.Items.Select(order => order.Id)];
        ids.Should().Equal("ORD-10003", "ORD-10002");
        OrderSummaryDto second = page.Items[1];
        second.ItemCount.Should().Be(2);
        second.TotalAmount.Should().Be(75.00m);
    }

    [Fact]
    [Trait("Category", "Query")]
    public async Task Another_Customer_Should_See_An_Empty_Page()
    {
        // Arrange
        await _database.PlaceAsync("key-1", new RequestedItem("TEST-001", 1));
        await using TestScope scope = _database.CreateScope();

        // Act
        PagedResult<OrderSummaryDto> page = await scope.Queries
            .GetCustomerPageAsync("CUST-2002", 1, 20, default);

        // Assert
        page.TotalCount.Should().Be(0);
        page.Items.Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Idempotency")]
    public async Task The_Key_Should_Find_The_Order_And_Its_Request_Hash()
    {
        // Arrange
        OrderId id = await _database.PlaceAsync(
            "key-1", new RequestedItem("TEST-001", 1));
        await using TestScope scope = _database.CreateScope();

        // Act
        IdempotentOrder? found = await scope.Queries
            .FindByIdempotencyKeyAsync(
                TestDatabase.CustomerId, "key-1", default);
        IdempotentOrder? unknown = await scope.Queries
            .FindByIdempotencyKeyAsync(
                TestDatabase.CustomerId, "key-2", default);

        // Assert
        found.Should().NotBeNull();
        found!.Order.Id.Should().Be(id.ToString());
        found.RequestHash.Should().Be(TestScope.RequestHash);
        unknown.Should().BeNull();
    }
}
