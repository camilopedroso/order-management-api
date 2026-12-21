using OrderManagement.Domain.Common.Models;

namespace OrderManagement.Domain.OrderAggregate.Events;

/// <summary>
///     The payment of an order was approved. The warehouse service starts
///     preparing the shipment from this event.
/// </summary>
/// <remarks>
///     Saga: it ends step 3a (the payment was approved and the order
///     confirmed) and starts step 4 in the warehouse service. See the
///     remarks of <c>Order</c> for the whole saga.
/// </remarks>
/// <param name="OrderId">
///     The number of the order's id: 10001 for ORD-10001.
/// </param>
public sealed record OrderConfirmedDomainEvent(long OrderId) : IDomainEvent;
