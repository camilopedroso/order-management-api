using OrderManagement.Domain.Common.Models;

namespace OrderManagement.Domain.OrderAggregate.Events;

/// <summary>
///     The customer cancelled an order. The warehouse service drops the
///     shipment, if it is still preparing one.
/// </summary>
/// <param name="OrderId">
///     The number of the order's id: 10001 for ORD-10001.
/// </param>
public sealed record OrderCancelledDomainEvent(long OrderId) : IDomainEvent;
