using OrderManagement.Domain.Common.Models;

namespace OrderManagement.Domain.OrderAggregate.Events;

/// <summary>
///     An order was placed and its stock reserved. The payment service
///     starts from this event.
/// </summary>
/// <param name="OrderId">
///     The number of the order's id: 10001 for ORD-10001.
/// </param>
/// <param name="CustomerId">Who placed the order.</param>
/// <param name="TotalAmount">How much the payment is for.</param>
/// <remarks>
///     Saga: it ends step 1 (the order and its stock reservation were
///     committed) and starts step 2 in the payment service. See the remarks
///     of <c>Order</c> for the whole saga.
///     It is stored in the outbox under its full type name, as JSON:
///     renaming, moving or changing it breaks the messages still pending.
///     The values are plain types, not domain types, for the same reason.
/// </remarks>
public sealed record OrderCreatedDomainEvent(
    long OrderId,
    string CustomerId,
    decimal TotalAmount) : IDomainEvent;
