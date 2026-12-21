using OrderManagement.Domain.Common.Models;

namespace OrderManagement.Domain.OrderAggregate.Events;

/// <summary>
///     The payment of an order was approved. The warehouse service starts
///     preparing the shipment from this event.
/// </summary>
/// <param name="OrderId">
///     The number of the order's id: 10001 for ORD-10001.
/// </param>
public sealed record OrderConfirmedDomainEvent(long OrderId) : IDomainEvent;
