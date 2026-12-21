namespace OrderManagement.Domain.OrderAggregate;

/// <summary>
///     Where an order is in its life cycle. The assessment does not define
///     the statuses; these are an assumption, documented in the README.
/// </summary>
/// <remarks>
///     Pending → Confirmed → Shipped, and Cancelled from Pending or
///     Confirmed. Shipped and Cancelled are final.
/// </remarks>
public enum OrderStatus
{
    /// <summary>Created, stock reserved, not yet processed.</summary>
    Pending,

    /// <summary>Processed in the background after it was created.</summary>
    Confirmed,

    /// <summary>Left the warehouse: it can no longer be cancelled.</summary>
    Shipped,

    /// <summary>Cancelled by the customer; its stock was given back.</summary>
    Cancelled
}
