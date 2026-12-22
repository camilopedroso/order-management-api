using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Orders.Commands.ExpireOrderPayment;

/// <summary>
///     No answer to an order's payment arrived in time: the order becomes
///     Cancelled and its stock goes back.
/// </summary>
/// <remarks>
///     Sent by the payment deadline's background worker, not by an
///     endpoint.
/// </remarks>
public sealed record ExpireOrderPaymentCommand(OrderId OrderId)
    : ICommand<Result<OrderDto>>;
