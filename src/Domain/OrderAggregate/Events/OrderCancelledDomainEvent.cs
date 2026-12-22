using OrderManagement.Domain.Common.Models;

namespace OrderManagement.Domain.OrderAggregate.Events;

/// <summary>
///     An order was cancelled, by the customer or by the payment deadline.
///     The warehouse service drops the shipment, if it is still preparing
///     one.
/// </summary>
/// <remarks>
///     Saga: not a step, but news that crosses the saga. The warehouse
///     drops the shipment it is preparing; if it has already shipped, its
///     OrderShipped will find a cancelled order (see the races in the
///     remarks of <c>Order</c>).
///     What a fuller saga would also do: the payment service would refund
///     an order that was already paid. It is left out to keep the payment
///     service small.
/// </remarks>
/// <param name="OrderId">
///     The number of the order's id: 10001 for ORD-10001.
/// </param>
public sealed record OrderCancelledDomainEvent(long OrderId) : IDomainEvent;
