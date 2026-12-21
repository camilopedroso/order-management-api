using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Orders.Commands.ShipOrder;

/// <summary>
///     The warehouse service shipped an order: from now on it cannot be
///     cancelled.
/// </summary>
/// <remarks>
///     Sent by the consumer of the warehouse service's messages, not by an
///     endpoint.
/// </remarks>
public sealed record ShipOrderCommand(OrderId OrderId)
    : ICommand<Result<OrderDto>>;
