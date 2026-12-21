using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Orders.Commands.CancelOrder;

/// <summary>Cancels an order, giving its stock back.</summary>
/// <param name="OrderId">The id as the client wrote it: ORD-10001.</param>
public sealed record CancelOrderCommand(string OrderId)
    : ICommand<Result<OrderDto>>;
