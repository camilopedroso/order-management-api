namespace OrderManagement.Application.Orders;

/// <summary>
///     An order found by its idempotency key, with the fingerprint of the
///     request that created it.
/// </summary>
/// <param name="Order">The order, as it is now.</param>
/// <param name="RequestHash">
///     The fingerprint saved with the key, compared with the new request's.
/// </param>
public sealed record IdempotentOrder(OrderDto Order, string RequestHash);
