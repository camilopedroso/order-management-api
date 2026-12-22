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
///     <para>
///         The class knows nothing about persistence. The idempotency key
///         that prevents duplicate orders is not here either: it belongs to
///         the request, not to the business, and the Application and the
///         Infrastructure deal with it.
///     </para>
///     <para>
///         THE ORDER SAGA: an order's status is the state of a saga. This
///         is the overview; each method says which step it runs.
///     </para>
///     <para>
///         What a saga is: a sequence of local transactions, one per
///         service, each one publishing the event that starts the next.
///         Why it is needed: an order involves three services (Orders,
///         Payment and Warehouse), each with its own database.
///         Why not one transaction: a database transaction cannot cover
///         three databases and a message broker.
///         Why not a distributed transaction (two-phase commit): it locks
///         rows in every database until all services answer, so one slow
///         service stops the others; RabbitMQ does not support it either.
///         What the saga gains: each service commits on its own and moves
///         on, even when another one is slow or offline.
///         What the saga gives up: atomicity across the services; a step
///         that fails is undone by a compensation (below).
///     </para>
///     <para>
///         Choreography: there is no coordinator; each service listens to
///         the events it cares about and reacts on its own.
///         The alternative, orchestration: a coordinator tells each
///         service what to do; clearer with many steps, but one more
///         component to build and keep running.
///         Why choreography here: three services and five steps are easy
///         to follow without a coordinator.
///     </para>
///     <para>
///         The steps:
///         1. Orders: <see cref="Place"/> reserves the stock and creates
///            the order as Pending; OrderCreated goes to the outbox.
///         2. Payment: approves or refuses the payment, and publishes
///            PaymentApproved or PaymentRejected.
///         3a. Orders: <see cref="Confirm"/> (payment approved) makes it
///             Confirmed; OrderConfirmed goes to the outbox.
///         3b. Orders: <see cref="RejectPayment"/> (payment refused) makes
///             it PaymentRejected and gives the stock back: a compensation.
///         4. Warehouse: prepares the shipment and, after the preparation
///            time, publishes OrderShipped.
///         5. Orders: <see cref="Ship"/> makes it Shipped. The saga is
///            over.
///     </para>
///     <para>
///         Compensation: a new transaction that undoes a step already
///         committed, because a saga cannot roll it back.
///         Example: <see cref="RejectPayment"/> gives back the stock that
///         <see cref="Place"/> reserved.
///         With no answer at all, <see cref="ExpirePayment"/> does the same
///         after a deadline, so no order waits forever.
///         Why "undo" and not "erase": other requests saw the reservation
///         while it lasted; the compensation reverses it, it does not hide
///         it.
///     </para>
///     <para>
///         Lost isolation (the I of ACID): between the steps, others see
///         the order half done, and events can cross each other.
///         Race 1: the customer cancels during the payment; the late
///         PaymentApproved finds a Cancelled order, <see cref="Confirm"/>
///         refuses it, and the payment must be refunded.
///         Race 2: the customer cancels while the warehouse ships; the late
///         OrderShipped finds a Cancelled order, <see cref="Ship"/> refuses
///         it, and a return must start.
///         Semantic lock: each method accepts only the statuses it expects,
///         so a late event never moves the order backwards.
///     </para>
///     <para>
///         Outbox: the event is saved in the same transaction as the
///         change, so a committed change never loses its event.
///         At least once: a message may arrive twice, but never zero times.
///         Inbox: each consumer records the messages it processed, so a
///         message delivered twice is applied only once.
///     </para>
/// </remarks>
public sealed class Order : AggregateRoot<OrderId>
{
    public const int CustomerIdMaxLength = 50;

    private Order(
        OrderId id,
        string customerId,
        OrderStatus status,
        DateTimeOffset createdAt,
        IReadOnlyList<OrderItem> orderItems)
        : base(id)
    {
        CustomerId = customerId;
        Status = status;
        CreatedAt = createdAt;
        Items = [.. orderItems];
        TotalAmount = CalculateTotal(orderItems);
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
    ///     Saga: step 1, the first local transaction (see the class's
    ///     remarks).
    ///     Why the stock is reserved before the payment: so that two
    ///     customers never pay for the same last unit. If the payment is
    ///     refused, the compensation (<see cref="RejectPayment"/>) gives it
    ///     back.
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
        List<OrderItem> orderItems = [];

        foreach (ProductQuantity orderLine in quantities)
        {
            // CheckStock made sure the sum fits the stock, so it fits an int.
            int quantity = (int)orderLine.Quantity;
            orderLine.Product.Reserve(quantity);

            // product.Id, not the requested id: the id as the catalog writes
            // it, whatever case the client used.
            OrderItem orderItem = OrderItem.Create(
                orderLine.Product.Id, quantity, orderLine.Product.Price);
            orderItems.Add(orderItem);
        }

        string trimmedCustomerId = customerId.Trim();
        Order order = new(
            id, trimmedCustomerId, OrderStatus.Pending, createdAt, orderItems);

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
        IReadOnlyList<OrderItem> orderItems)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
        ArgumentOutOfRangeException.ThrowIfZero(orderItems.Count);

        Order order = new(id, customerId, status, createdAt, orderItems);
        return order;
    }

    /// <summary>
    ///     Marks the order as paid, raising
    ///     <see cref="OrderConfirmedDomainEvent"/>, which tells the warehouse
    ///     to prepare the shipment.
    /// </summary>
    /// <remarks>
    ///     Saga: step 3a, when the payment service reports that the payment
    ///     was approved (see the class's remarks).
    ///     What happens if the order is no longer Pending: the customer
    ///     cancelled while the payment was being processed. The method
    ///     refuses, the order stays Cancelled, and the caller learns that
    ///     the payment must be refunded: the race of the saga's lost
    ///     isolation.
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
    ///     Saga: step 3b, the compensation of step 1 (see the class's
    ///     remarks), when the payment service reports that the payment was
    ///     refused.
    ///     What a compensation is: the stock reservation of
    ///     <see cref="Place"/> was already committed, so it cannot be rolled
    ///     back; this new transaction does the opposite and gives the stock
    ///     back.
    ///     Why the products are passed in: the stock goes back together with
    ///     the status change, and only once.
    ///     What happens if the order is no longer Pending: the customer
    ///     cancelled first, and the cancel already gave the stock back. The
    ///     method refuses, so the stock is not given back twice.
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
    ///     Cancels an order whose payment got no answer in time and gives
    ///     its stock back, raising <see cref="OrderCancelledDomainEvent"/>.
    /// </summary>
    /// <remarks>
    ///     Saga: a compensation, like <see cref="RejectPayment"/>, for when
    ///     step 2 never answers (see the class's remarks).
    ///     Why not <see cref="Cancel"/>: that one also accepts a Confirmed
    ///     order, because the customer may cancel it. The deadline must
    ///     not: if the payment is approved at the last moment, the order is
    ///     paid and goes on.
    ///     Who decides that the time is over: the caller; the domain has no
    ///     clock.
    /// </remarks>
    /// <param name="products">
    ///     The products of the order's items, loaded by the caller.
    /// </param>
    /// <returns>
    ///     The order, or <c>Order.CannotExpirePayment</c> when it is not
    ///     <see cref="OrderStatus.Pending"/>.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     A product of the order is missing from
    ///     <paramref name="products"/>: a bug of the caller.
    /// </exception>
    public Result<Order> ExpirePayment(IReadOnlyCollection<Product> products)
    {
        if (Status != OrderStatus.Pending)
        {
            return Errors.Orders.CannotExpirePayment(Status);
        }

        ReleaseStock(products);
        Status = OrderStatus.Cancelled;

        OrderCancelledDomainEvent domainEvent = new(Id.Number);
        RaiseDomainEvent(domainEvent);

        return this;
    }

    /// <summary>
    ///     Marks the order as shipped; from then on it cannot be cancelled.
    /// </summary>
    /// <remarks>
    ///     Saga: step 5, the last one (see the class's remarks), when the
    ///     warehouse service reports that the order left the warehouse.
    ///     Why it cannot be cancelled afterwards: the goods are on their
    ///     way; undoing it would take a return, which is another process.
    ///     What happens if the order was cancelled in the meantime: the
    ///     method refuses, the order stays Cancelled, and the caller learns
    ///     that a return must start: the second race of the saga's lost
    ///     isolation.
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
    ///     Saga: not a step, but a request from the customer that can cross
    ///     the saga's events (see the races in the class's remarks). The
    ///     event it raises reaches the warehouse, which drops the shipment
    ///     it may be preparing.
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
    // Cancel, RejectPayment and ExpirePayment.
    private void ReleaseStock(IReadOnlyCollection<Product> products)
    {
        Dictionary<string, Product> productsById = products.ToDictionary(
            product => product.Id, StringComparer.OrdinalIgnoreCase);

        // Every product is checked before any stock changes, so a missing
        // one leaves everything as it was.
        foreach (OrderItem orderItem in Items)
        {
            if (!productsById.ContainsKey(orderItem.ProductId))
            {
                throw new InvalidOperationException(
                    $"Product '{orderItem.ProductId}' of order {Id} was not "
                    + "loaded.");
            }
        }

        foreach (OrderItem orderItem in Items)
        {
            Product product = productsById[orderItem.ProductId];
            product.Release(orderItem.Quantity);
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
                orderLine => orderLine.Product == product);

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

        foreach (ProductQuantity orderLine in quantities)
        {
            // A sum beyond an int is beyond any stock too.
            bool hasStock = orderLine.Quantity <= int.MaxValue
                && orderLine.Product.HasStockFor((int)orderLine.Quantity);

            if (!hasStock)
            {
                Error insufficientStock =
                    Errors.Products.InsufficientStock(orderLine.Product.Id);
                errors.Add(insufficientStock);
            }
        }

        return errors;
    }

    private static decimal CalculateTotal(IReadOnlyList<OrderItem> orderItems)
    {
        decimal total = 0;

        foreach (OrderItem orderItem in orderItems)
        {
            total += orderItem.Subtotal;
        }

        return total;
    }

    // A product and how many units of it the order asks for, all its items
    // added up.
    private sealed record ProductQuantity(Product Product, long Quantity);
}
