using Microsoft.EntityFrameworkCore;
using OrderManagement.Application.Common.Idempotency;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;
using OrderManagement.Infrastructure.Persistence;
using OrderManagement.Infrastructure.Persistence.DataModels;
using OrderManagement.Infrastructure.Persistence.Queries;
using OrderManagement.Infrastructure.Persistence.Repositories;
using OrderManagement.Tests.Shared;

namespace OrderManagement.Infrastructure.IntegrationTests;

/// <summary>A migrated database of one test, and what it needs.</summary>
internal sealed class TestDatabase(SqlServerFixture sqlServer)
{
    public const string CustomerId = "CUST-1001";

    public static readonly DateTimeOffset Now =
        new(2026, 11, 27, 14, 0, 0, TimeSpan.Zero);

    private readonly string _connectionString =
        sqlServer.CreateDatabaseConnectionString();

    public TestClock Clock { get; } = new(Now);

    public string ConnectionString => _connectionString;

    public async Task CreateAsync()
    {
        await using OrderManagementDbContext context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DeleteAsync()
    {
        await using OrderManagementDbContext context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }

    public OrderManagementDbContext CreateContext()
    {
        DbContextOptions<OrderManagementDbContext> options =
            new DbContextOptionsBuilder<OrderManagementDbContext>()
                .UseSqlServer(_connectionString)
                .Options;

        OrderManagementDbContext context = new(options);
        return context;
    }

    /// <summary>
    ///     What one request gets from the container: a context, and the
    ///     repositories and unit of work sharing one tracker.
    /// </summary>
    public TestScope CreateScope()
    {
        OrderManagementDbContext context = CreateContext();
        DomainObjectTracker tracker = new();

        TestScope scope = new(
            context,
            new OrderRepository(context, tracker),
            new ProductRepository(context, tracker),
            new OrderIdGenerator(context),
            new UnitOfWork(context, tracker, Clock),
            new OrderQueries(context));
        return scope;
    }

    public async Task AddProductAsync(string id, decimal price, int stock)
    {
        Product product =
            Product.Create(id, $"Product {id}", price, stock).Value;
        ProductDataModel row = DataModelMapper.ToDataModel(product);

        await using OrderManagementDbContext context = CreateContext();
        context.Products.Add(row);
        await context.SaveChangesAsync();
    }

    /// <summary>
    ///     Places and saves an order in its own scope, as one request would.
    /// </summary>
    public async Task<OrderId> PlaceAsync(
        string idempotencyKey,
        params RequestedItem[] orderItems)
    {
        await using TestScope scope = CreateScope();
        Order order = await scope.PlaceAsync(idempotencyKey, orderItems, Clock);
        await scope.UnitOfWork.SaveChangesAsync(default);

        return order.Id;
    }

    /// <summary>The stock as stored, read without any tracker.</summary>
    public async Task<int> StockOfAsync(string productId)
    {
        await using OrderManagementDbContext context = CreateContext();
        int stock = await context.Products
            .Where(product => product.Id == productId)
            .Select(product => product.StockQuantity)
            .SingleAsync();

        return stock;
    }
}

internal sealed record TestScope(
    OrderManagementDbContext Context,
    OrderRepository Orders,
    ProductRepository Products,
    OrderIdGenerator IdGenerator,
    UnitOfWork UnitOfWork,
    OrderQueries Queries) : IAsyncDisposable
{
    // Any 64 characters: these tests do not compare hashes.
    public static readonly string RequestHash = new('a', 64);

    /// <summary>
    ///     The steps of the place-order handler: load the products, take an
    ///     id, place the order and add it. Nothing is saved.
    /// </summary>
    public async Task<Order> PlaceAsync(
        string idempotencyKey,
        RequestedItem[] orderItems,
        TimeProvider clock)
    {
        List<string> productIds =
            [.. orderItems.Select(orderItem => orderItem.ProductId)];
        IReadOnlyList<Product> products =
            await Products.GetByIdsAsync(productIds, default);
        OrderId id = await IdGenerator.NextAsync(default);
        DateTimeOffset utcNow = clock.GetUtcNow();

        Order order = Order
            .Place(id, TestDatabase.CustomerId, orderItems, products, utcNow)
            .Value;
        IdempotencyKey key = new(idempotencyKey, RequestHash);
        Orders.Add(order, key);

        return order;
    }

    public ValueTask DisposeAsync()
    {
        ValueTask disposed = Context.DisposeAsync();
        return disposed;
    }
}

internal sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; private set; } = start;

    public override DateTimeOffset GetUtcNow()
    {
        return Now;
    }

    public void Advance(TimeSpan duration)
    {
        Now += duration;
    }
}
