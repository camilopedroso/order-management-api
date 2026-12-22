using OrderManagement.Application.Common.Idempotency;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;
using OrderManagement.Infrastructure.Persistence.DataModels;

namespace OrderManagement.Infrastructure.Persistence;

/// <summary>
///     The aggregates of the current request that the unit of work must
///     save: the orders added and the orders and products loaded.
/// </summary>
/// <remarks>
///     Why: EF Core tracks data models, not aggregates, so its change
///     tracker sees neither the aggregates nor their domain events. This class
///     keeps them, with what was read for each one.
///     How it is used: the repositories register what they add and load;
///     the <c>UnitOfWork</c> finds what changed in each aggregate, takes
///     the events to the outbox and saves.
///     Lifetime: scoped, so a repository and the unit of work share it
///     during one request, and nothing leaks to the next.
/// </remarks>
internal sealed class DomainObjectTracker
{
    private readonly List<AddedOrder> _addedOrders = [];
    private readonly List<LoadedOrder> _loadedOrders = [];
    private readonly List<LoadedProduct> _loadedProducts = [];

    public IReadOnlyList<AddedOrder> AddedOrders => _addedOrders;

    public IReadOnlyList<LoadedOrder> LoadedOrders => _loadedOrders;

    public IReadOnlyList<LoadedProduct> LoadedProducts => _loadedProducts;

    /// <summary>
    ///     Called by <c>OrderRepository.Add</c>. Nothing is sent to the
    ///     database here.
    /// </summary>
    public void Add(Order order, IdempotencyKey key)
    {
        AddedOrder added = new(order, key);
        _addedOrders.Add(added);
    }

    /// <summary>
    ///     Called by the unit of work once the new orders were handed to EF,
    ///     so a second save in the same request does not insert them again.
    /// </summary>
    public void ClearAdded()
    {
        _addedOrders.Clear();
    }

    /// <summary>
    ///     From here on, what changes in the order is saved by the next
    ///     <c>SaveChangesAsync</c>, without the handler calling anything.
    /// </summary>
    public void Track(Order order, OrderDataModel row)
    {
        LoadedOrder loaded = new(order, row);
        _loadedOrders.Add(loaded);
    }

    /// <summary>
    ///     From here on, what an order reserves or gives back of the
    ///     product is saved by the next <c>SaveChangesAsync</c>.
    /// </summary>
    public void Track(Product product)
    {
        LoadedProduct loaded = new(product);
        _loadedProducts.Add(loaded);
    }

    /// <summary>
    ///     The order already loaded with this id, if any (an identity map).
    /// </summary>
    /// <remarks>
    ///     Why: loading the same id twice in one request returns the same
    ///     object, so two copies of one order never compete over which
    ///     change wins.
    /// </remarks>
    public Order? FindOrder(OrderId id)
    {
        LoadedOrder? loaded =
            _loadedOrders.Find(item => item.Order.Id == id);
        return loaded?.Order;
    }

    /// <summary>The product already loaded with this id, if any.</summary>
    public Product? FindProduct(string id)
    {
        LoadedProduct? loaded =
            _loadedProducts.Find(item => item.Product.Id == id);
        return loaded?.Product;
    }
}

/// <summary>A new order and the idempotency key of its request.</summary>
internal sealed record AddedOrder(Order Order, IdempotencyKey Key);

/// <summary>An order and the row EF tracks for it.</summary>
internal sealed record LoadedOrder(Order Order, OrderDataModel Row);

/// <summary>A product and the stock it had when it was read.</summary>
/// <remarks>
///     Why not the row, as for an order: the unit of work does not save the
///     product's stock, only the difference from this value.
/// </remarks>
internal sealed class LoadedProduct(Product product)
{
    public Product Product { get; } = product;

    /// <summary>Updated by the unit of work after each save.</summary>
    public int SavedStock { get; set; } = product.StockQuantity;
}
