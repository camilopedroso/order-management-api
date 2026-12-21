using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Models;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate.Events;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Domain.OrderAggregate;

/// <summary>
///     A customer's order: its items, the total and where it is in its life
///     cycle (<see cref="OrderStatus"/>). It is the aggregate root of the
///     orders: repositories load and save it whole, with its items.
/// </summary>
/// <remarks>
///     The class knows nothing about persistence. The idempotency key that
///     prevents duplicate orders is not here either: it belongs to the
///     request, not to the business, and the Application and the
///     Infrastructure deal with it.
/// </remarks>
public sealed class Order : AggregateRoot<OrderId>
{
    public const int CustomerIdMaxLength = 50;

    private Order(
        OrderId id,
        string customerId,
        OrderStatus status,
        DateTimeOffset createdAt,
        IReadOnlyList<OrderItem> items)
        : base(id)
    {
        CustomerId = customerId;
        Status = status;
        CreatedAt = createdAt;
        Items = [.. items];
        TotalAmount = CalculateTotal(items);
    }

    /// <summary>
    ///     Who placed the order, as the client identifies them (CUST-1001).
    ///     There is no customer entity: managing customers is out of the
    ///     assessment's scope.
    /// </summary>
    public string CustomerId { get; }

    public OrderStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }

    /// <summary>
    ///     At least one; they never change after the order is placed.
    /// </summary>
    public IReadOnlyList<OrderItem> Items { get; }

    /// <summary>
    ///     The sum of the items' subtotals, calculated here and never taken
    ///     from the client.
    /// </summary>
    public decimal TotalAmount { get; }

    /// <summary>
    /// *factory*
    ///     Places an order: checks the request, checks that every product has
    ///     enough stock, reserves it and creates the order as
    ///     <see cref="OrderStatus.Pending"/>, raising
    ///     <see cref="OrderCreatedDomainEvent"/>.
    /// </summary>
    /// <remarks>
    ///     Why the stock is reserved here, and not by the caller: this is
    ///     the only way to create an order, so an order can never exist
    ///     without its stock reserved.
    ///     All or nothing: if anything fails, no product is changed.
    ///     The same product in more than one item becomes a single item with
    ///     the quantities added up, as in a shopping cart: a second click may
    ///     have been on purpose, and only the customer knows.
    ///     The two kinds of failure are reported in two rounds: first the
    ///     invalid input (400); then, only when the request is valid, every
    ///     product without enough stock (409).
    /// </remarks>
    /// <param name="id">
    ///     The id for the new order, taken by the caller from the database
    ///     sequence. If the order is refused, the number is not used again:
    ///     the sequence may have gaps.
    /// </param>
    /// <param name="customerId">Who is placing the order.</param>
    /// <param name="requestedItems">The items, as the client sent them.</param>
    /// <param name="products">
    ///     The products the items refer to, loaded by the caller. A missing
    ///     one becomes <c>Product.NotFound</c>; extra ones are ignored.
    /// </param>
    /// <param name="createdAt">
    ///     Now, from the caller's clock (the domain has none, so tests can
    ///     choose the time).
    /// </param>
    public static Result<Order> Place(
        OrderId id,
        string customerId,
        IReadOnlyList<RequestedItem> requestedItems,
        IReadOnlyCollection<Product> products,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(id);

        // Ids are compared ignoring case, as the database does (SQL Server's
        // default collation): "prod-001" finds PROD-001.
        Dictionary<string, Product> productsById = products.ToDictionary(
            product => product.Id, StringComparer.OrdinalIgnoreCase);

        List<Error> inputErrors =
            CheckRequest(customerId, requestedItems, productsById);

        if (inputErrors.Count > 0)
        {
            return inputErrors;
        }

        List<ProductQuantity> quantities =
            AddUpByProduct(requestedItems, productsById);
        List<Error> stockErrors = CheckStock(quantities);

        if (stockErrors.Count > 0)
        {
            return stockErrors;
        }

        // From here on nothing can fail: every check has been done.
        List<OrderItem> items = [];

        foreach (ProductQuantity line in quantities)
        {
            // CheckStock made sure the sum fits the stock, so it fits an int.
            int quantity = (int)line.Quantity;
            line.Product.Reserve(quantity);

            // product.Id, not the requested id: the id as the catalog writes
            // it, whatever case the client used.
            OrderItem item = OrderItem.Create(
                line.Product.Id, quantity, line.Product.Price);
            items.Add(item);
        }

        string trimmedCustomerId = customerId.Trim();
        Order order = new(
            id, trimmedCustomerId, OrderStatus.Pending, createdAt, items);

        // Only recorded in the aggregate: the unit of work writes it to the
        // outbox in the same transaction as the order and the stock.
        OrderCreatedDomainEvent domainEvent = new(
            order.Id.Number, order.CustomerId, order.TotalAmount);
        order.RaiseDomainEvent(domainEvent);

        return order;
    }

    /// <summary>
    ///     Rebuilds an order that already exists, from what was stored. No
    ///     event is raised: the order is not being placed now.
    /// </summary>
    /// <remarks>
    ///     Where it is used: by the Infrastructure, when a repository loads
    ///     an order.
    /// </remarks>
    /// <exception cref="ArgumentException">
    ///     A blank customer id or no items: a bug of the caller, since only
    ///     valid orders are stored.
    /// </exception>
    public static Order Restore(
        OrderId id,
        string customerId,
        OrderStatus status,
        DateTimeOffset createdAt,
        IReadOnlyList<OrderItem> items)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
        ArgumentOutOfRangeException.ThrowIfZero(items.Count);

        Order order = new(id, customerId, status, createdAt, items);
        return order;
    }

    /// <summary>
    ///     Marks the order as paid, raising
    ///     <see cref="OrderConfirmedDomainEvent"/>, which tells the warehouse
    ///     to prepare the shipment.
    /// </summary>
    /// <remarks>
    ///     Where it is used: when the payment service reports that the
    ///     payment was approved.
    /// </remarks>
    /// <returns>
    ///     The order, or <c>Order.CannotBeConfirmed</c> when it is not
    ///     <see cref="OrderStatus.Pending"/> (for example, it was cancelled
    ///     while the payment was being processed).
    /// </returns>
    public Result<Order> Confirm()
    {
        if (Status != OrderStatus.Pending)
        {
            return Errors.Orders.CannotBeConfirmed(Status);
        }

        Status = OrderStatus.Confirmed;

        OrderConfirmedDomainEvent domainEvent = new(Id.Number);
        RaiseDomainEvent(domainEvent);

        return this;
    }

    /// <summary>
    ///     Marks the payment as refused and gives the stock back: the
    ///     compensating action of the order's saga.
    /// </summary>
    /// <remarks>
    ///     Where it is used: when the payment service reports that the
    ///     payment was refused.
    ///     Why the products are passed in: the same as in
    ///     <see cref="Cancel"/>; the stock goes back together with the status
    ///     change, and only once.
    /// </remarks>
    /// <param name="products">
    ///     The products of the order's items, loaded by the caller.
    /// </param>
    /// <returns>
    ///     The order, or <c>Order.CannotRejectPayment</c> when it is not
    ///     <see cref="OrderStatus.Pending"/> (for example, it was cancelled
    ///     while the payment was being processed).
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     A product of the order is missing from
    ///     <paramref name="products"/>: a bug of the caller.
    /// </exception>
    public Result<Order> RejectPayment(IReadOnlyCollection<Product> products)
    {
        if (Status != OrderStatus.Pending)
        {
            return Errors.Orders.CannotRejectPayment(Status);
        }

        ReleaseStock(products);
        Status = OrderStatus.PaymentRejected;

        return this;
    }

    /// <summary>
    ///     Marks the order as shipped; from then on it cannot be cancelled.
    /// </summary>
    /// <remarks>
    ///     Where it is used: when the warehouse service reports that the
    ///     order left the warehouse.
    /// </remarks>
    public Result<Order> Ship()
    {
        if (Status != OrderStatus.Confirmed)
        {
            return Errors.Orders.CannotBeShipped(Status);
        }

        Status = OrderStatus.Shipped;
        return this;
    }

    /// <summary>
    ///     Cancels the order and gives its stock back to the products,
    ///     raising <see cref="OrderCancelledDomainEvent"/>, which tells the
    ///     warehouse to drop a shipment it may be preparing.
    /// </summary>
    /// <remarks>
    ///     Why the products are passed in: giving the stock back is part of
    ///     cancelling, so it happens here, together with the status change,
    ///     and it can only happen once (a second cancel is refused).
    /// </remarks>
    /// <param name="products">
    ///     The products of the order's items, loaded by the caller.
    /// </param>
    /// <returns>
    ///     The order, or <c>Order.CannotBeCancelled</c> when it is already
    ///     <see cref="OrderStatus.Shipped"/>,
    ///     <see cref="OrderStatus.Cancelled"/> or
    ///     <see cref="OrderStatus.PaymentRejected"/>.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     A product of the order is missing from
    ///     <paramref name="products"/>: a bug of the caller.
    /// </exception>
    public Result<Order> Cancel(IReadOnlyCollection<Product> products)
    {
        bool cancellable = Status is OrderStatus.Pending
            or OrderStatus.Confirmed;

        if (!cancellable)
        {
            return Errors.Orders.CannotBeCancelled(Status);
        }

        ReleaseStock(products);
        Status = OrderStatus.Cancelled;

        OrderCancelledDomainEvent domainEvent = new(Id.Number);
        RaiseDomainEvent(domainEvent);

        return this;
    }

    // Gives every item's quantity back to its product: the shared part of
    // Cancel and RejectPayment.
    private void ReleaseStock(IReadOnlyCollection<Product> products)
    {
        Dictionary<string, Product> productsById = products.ToDictionary(
            product => product.Id, StringComparer.OrdinalIgnoreCase);

        // Every product is checked before any stock changes, so a missing
        // one leaves everything as it was.
        foreach (OrderItem item in Items)
        {
            if (!productsById.ContainsKey(item.ProductId))
            {
                throw new InvalidOperationException(
                    $"Product '{item.ProductId}' of order {Id} was not "
                    + "loaded.");
            }
        }

        foreach (OrderItem item in Items)
        {
            Product product = productsById[item.ProductId];
            product.Release(item.Quantity);
        }
    }

    // The first round of Place: what is wrong with the request itself,
    // every problem at once, each one pointing to its field.
    private static List<Error> CheckRequest(
        string customerId,
        IReadOnlyList<RequestedItem> requestedItems,
        Dictionary<string, Product> productsById)
    {
        List<Error> errors = [];

        string trimmedCustomerId = customerId?.Trim() ?? "";

        if (trimmedCustomerId.Length == 0
            || trimmedCustomerId.Length > CustomerIdMaxLength)
        {
            errors.Add(Errors.Orders.InvalidCustomerId);
        }

        if (requestedItems.Count == 0)
        {
            errors.Add(Errors.Orders.NoItems);
        }

        for (int index = 0; index < requestedItems.Count; index++)
        {
            RequestedItem requested = requestedItems[index];
            string productField = $"Items[{index}].ProductId";
            string quantityField = $"Items[{index}].Quantity";

            if (requested.Quantity <= 0)
            {
                Error invalidQuantity =
                    Errors.Orders.InvalidQuantity(quantityField);
                errors.Add(invalidQuantity);
            }

            // A blank id is refused before the lookups, which cannot take a
            // null key.
            if (string.IsNullOrWhiteSpace(requested.ProductId))
            {
                Error missing = Errors.Orders.MissingProductId(productField);
                errors.Add(missing);
                continue;
            }

            if (!productsById.ContainsKey(requested.ProductId))
            {
                Error notFound = Errors.Products.NotFound(
                    requested.ProductId, productField);
                errors.Add(notFound);
            }
        }

        return errors;
    }

    // One entry per product, in the order the products first appear, with
    // the quantities of all its items added up. Only for a valid request:
    // every product exists and every quantity is positive.
    private static List<ProductQuantity> AddUpByProduct(
        IReadOnlyList<RequestedItem> requestedItems,
        Dictionary<string, Product> productsById)
    {
        List<ProductQuantity> quantities = [];

        foreach (RequestedItem requested in requestedItems)
        {
            Product product = productsById[requested.ProductId];
            int index = quantities.FindIndex(
                line => line.Product == product);

            if (index < 0)
            {
                ProductQuantity first = new(product, requested.Quantity);
                quantities.Add(first);
                continue;
            }

            // long: two quantities near int.MaxValue cannot overflow.
            long sum = quantities[index].Quantity + requested.Quantity;
            ProductQuantity added = new(product, sum);
            quantities[index] = added;
        }

        return quantities;
    }

    // The second round of Place: every product without enough stock, not
    // only the first.
    private static List<Error> CheckStock(List<ProductQuantity> quantities)
    {
        List<Error> errors = [];

        foreach (ProductQuantity line in quantities)
        {
            // A sum beyond an int is beyond any stock too.
            bool hasStock = line.Quantity <= int.MaxValue
                && line.Product.HasStockFor((int)line.Quantity);

            if (!hasStock)
            {
                Error insufficientStock =
                    Errors.Products.InsufficientStock(line.Product.Id);
                errors.Add(insufficientStock);
            }
        }

        return errors;
    }

    private static decimal CalculateTotal(IReadOnlyList<OrderItem> items)
    {
        decimal total = 0;

        foreach (OrderItem item in items)
        {
            total += item.Subtotal;
        }

        return total;
    }

    // A product and how many units of it the order asks for, all its items
    // added up.
    private sealed record ProductQuantity(Product Product, long Quantity);
}
