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
    public async Task A_Page_Beyond_Any_List_Should_Be_Empty()
    {
        // Arrange
        await _database.PlaceAsync("key-1", new RequestedItem("TEST-001", 1));
        await using TestScope scope = _database.CreateScope();

        // Act: the offset does not fit in an int.
        PagedResult<OrderSummaryDto> page = await scope.Queries
            .GetCustomerPageAsync(
                TestDatabase.CustomerId, int.MaxValue, 100, default);

        // Assert
        page.TotalCount.Should().Be(1);
        page.Items.Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Query")]
    public async Task Cursor_Pages_Should_Show_Every_Order_Only_Once()
    {
        // Arrange: five orders; the first three at the same instant, so only
        // the id separates them, across two pages.
        for (int index = 1; index <= 5; index++)
        {
            if (index > 3)
            {
                _database.Clock.Advance(TimeSpan.FromMinutes(1));
            }

            await _database.PlaceAsync(
                $"key-{index}", new RequestedItem("TEST-001", 1));
        }

        await using TestScope scope = _database.CreateScope();

        // Act: a new order arrives after the first page was read.
        CursorPage<OrderSummaryDto> first = await ReadAsync(cursor: null);
        _database.Clock.Advance(TimeSpan.FromMinutes(1));
        await _database.PlaceAsync(
            "key-new", new RequestedItem("TEST-001", 1));
        CursorPage<OrderSummaryDto> second =
            await ReadAsync(first.NextCursor);
        CursorPage<OrderSummaryDto> third =
            await ReadAsync(second.NextCursor);

        // Assert: with page numbers, ORD-10004 would show up again on the
        // second page, pushed down by the new order.
        IdsOf(first).Should().Equal("ORD-10005", "ORD-10004");
        IdsOf(second).Should().Equal("ORD-10003", "ORD-10002");
        IdsOf(third).Should().Equal("ORD-10001");
        third.NextCursor.Should().BeNull();

        async Task<CursorPage<OrderSummaryDto>> ReadAsync(string? cursor)
        {
            OrderCursor? after = cursor is null
                ? null
                : OrderCursor.TryDecode(cursor);
            CursorPage<OrderSummaryDto> page = await scope.Queries
                .GetCustomerPageAfterAsync(
                    TestDatabase.CustomerId, after, 2, default);
            return page;
        }

        static List<string> IdsOf(CursorPage<OrderSummaryDto> page)
        {
            List<string> ids = [.. page.Items.Select(order => order.Id)];
            return ids;
        }
    }

    [Fact]
    [Trait("Category", "Query")]
    public async Task A_Full_Last_Page_Should_Have_No_Next_Cursor()
    {
        // Arrange: exactly one page.
        await _database.PlaceAsync("key-1", new RequestedItem("TEST-001", 1));
        await _database.PlaceAsync("key-2", new RequestedItem("TEST-001", 1));
        await using TestScope scope = _database.CreateScope();

        // Act
        CursorPage<OrderSummaryDto> page = await scope.Queries
            .GetCustomerPageAfterAsync(
                TestDatabase.CustomerId, after: null, 2, default);

        // Assert
        page.Items.Should().HaveCount(2);
        page.NextCursor.Should().BeNull();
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
