using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Orders.Commands.RejectOrderPayment;

/// <summary>
///     The payment service refused an order's payment: the order becomes
///     PaymentRejected and its stock goes back (the saga's compensation).
/// </summary>
/// <remarks>
///     Sent by the consumer of the payment service's messages, not by an
///     endpoint.
/// </remarks>
public sealed record RejectOrderPaymentCommand(OrderId OrderId)
    : ICommand<Result<OrderDto>>;
