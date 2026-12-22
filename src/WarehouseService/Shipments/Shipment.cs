namespace OrderManagement.WarehouseService.Shipments;

/// <summary>
///     A row of <c>[Shipping].[Shipments]</c>: the shipment of one order,
///     from its confirmation until it leaves, or until it is cancelled.
/// </summary>
/// <remarks>
///     The statuses:
///     - Preparing: the order was confirmed; the goods are being picked
///       until <see cref="ReadyAt"/>.
///     - Shipped: the goods left; <c>order.shipped</c> went to the outbox.
///     - Cancelled: the order was cancelled before the goods left.
///     Why a cancelled shipment may exist without ever being prepared:
///     <c>order.confirmed</c> and <c>order.cancelled</c> come through two
///     queues, so the cancel may arrive first. The row it leaves makes the
///     late confirmation ship nothing.
///     Why the status changes only through these methods: they are the
///     only moves the warehouse allows, and the rows the database accepts
///     (see the check constraints) match them.
/// </remarks>
internal sealed class Shipment
{
    /// <summary>Room for <c>ORD-</c> followed by any bigint.</summary>
    public const int OrderIdMaxLength = 32;

    private Shipment()
    {
    }

    /// <summary>
    ///     A version 7 Guid: it starts with the time, so the ids grow.
    /// </summary>
    public Guid Id { get; private init; } = Guid.CreateVersion7();

    /// <summary>
    ///     The order, as the orders service writes it: ORD-10001.
    /// </summary>
    public string OrderId { get; private init; } = string.Empty;

    public ShipmentStatus Status { get; private set; }

    /// <summary>When the warehouse first heard of the order, in UTC.</summary>
    public DateTime CreatedAt { get; private init; }

    /// <summary>
    ///     When the goods will be ready to leave; null for a shipment
    ///     cancelled before it was prepared.
    /// </summary>
    public DateTime? ReadyAt { get; private init; }

    public DateTime? ShippedAt { get; private set; }

    public DateTime? CancelledAt { get; private set; }

    /// <summary>
    ///     The row version: the cancel and the dispatch of the same
    ///     shipment may run at the same time, and only one of them wins.
    /// </summary>
    public byte[] RowVersion { get; private set; } = [];

    /// <summary>A confirmed order starts to be prepared.</summary>
    public static Shipment Prepare(
        string orderId,
        DateTime utcNow,
        TimeSpan preparationTime)
    {
        DateTime readyAt = utcNow + preparationTime;
        Shipment shipment = new()
        {
            OrderId = orderId,
            Status = ShipmentStatus.Preparing,
            CreatedAt = utcNow,
            ReadyAt = readyAt
        };

        return shipment;
    }

    /// <summary>
    ///     An order cancelled before its confirmation arrived: nothing to
    ///     prepare, and nothing to ship if the confirmation comes later.
    /// </summary>
    public static Shipment CancelledBeforePreparation(
        string orderId,
        DateTime utcNow)
    {
        Shipment shipment = new()
        {
            OrderId = orderId,
            Status = ShipmentStatus.Cancelled,
            CreatedAt = utcNow,
            CancelledAt = utcNow
        };

        return shipment;
    }

    /// <summary>The goods leave the warehouse.</summary>
    /// <exception cref="InvalidOperationException">
    ///     The shipment is not being prepared: a bug of the caller, which
    ///     only ships what is Preparing.
    /// </exception>
    public void Ship(DateTime utcNow)
    {
        if (Status != ShipmentStatus.Preparing)
        {
            throw new InvalidOperationException(
                $"The shipment of {OrderId} is {Status}; only a shipment "
                    + "being prepared can be shipped.");
        }

        Status = ShipmentStatus.Shipped;
        ShippedAt = utcNow;
    }

    /// <summary>The order was cancelled while it was being prepared.</summary>
    /// <returns>
    ///     False when the goods already left (or the shipment was already
    ///     cancelled): there is nothing to stop.
    /// </returns>
    public bool Cancel(DateTime utcNow)
    {
        if (Status != ShipmentStatus.Preparing)
        {
            return false;
        }

        Status = ShipmentStatus.Cancelled;
        CancelledAt = utcNow;
        return true;
    }
}

/// <summary>Where the shipment of an order is.</summary>
internal enum ShipmentStatus
{
    Preparing,
    Shipped,
    Cancelled
}
