using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Orders.Commands.ApproveOrderPayment;

/// <summary>
///     The payment service approved an order's payment: the order becomes
///     Confirmed and the warehouse is told to prepare it.
/// </summary>
/// <remarks>
///     Sent by the consumer of the payment service's messages, not by an
///     endpoint.
/// </remarks>
public sealed record ApproveOrderPaymentCommand(OrderId OrderId)
    : ICommand<Result<OrderDto>>;
