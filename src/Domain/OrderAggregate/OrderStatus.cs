namespace OrderManagement.Domain.OrderAggregate;

/// <summary>
///     Where an order is in its life cycle. The assessment does not define
///     the statuses; these are an assumption, documented in
///     docs/decisions.md.
/// </summary>
/// <remarks>
///     These are the states of the order saga: each step moves the order
///     from one to the next (see the remarks of <c>Order</c>).
///     Pending → Confirmed → Shipped; Cancelled from Pending or Confirmed;
///     PaymentRejected from Pending. Shipped, Cancelled and PaymentRejected
///     are final.
/// </remarks>
public enum OrderStatus
{
    /// <summary>Created, stock reserved, waiting for the payment.</summary>
    Pending,

    /// <summary>Paid; the warehouse is preparing the shipment.</summary>
    Confirmed,

    /// <summary>Left the warehouse: it can no longer be cancelled.</summary>
    Shipped,

    /// <summary>
    ///     Cancelled by the customer, or because no payment answer arrived
    ///     in time; its stock was given back.
    /// </summary>
    Cancelled,

    /// <summary>The payment was refused; its stock was given back.</summary>
    PaymentRejected
}
