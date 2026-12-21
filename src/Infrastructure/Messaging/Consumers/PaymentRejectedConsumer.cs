using Microsoft.Extensions.Logging;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Orders.Commands.RejectOrderPayment;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Infrastructure.Messaging.Messages;

namespace OrderManagement.Infrastructure.Messaging.Consumers;

/// <summary>
///     <c>payment.rejected</c>: the order becomes PaymentRejected and its
///     stock goes back.
/// </summary>
/// <remarks>
///     Saga: step 3b, the compensation (see the remarks of <c>Order</c>).
///     What happens if the customer cancelled first: the stock already went
///     back with the cancel, and no money was taken. There is nothing left
///     to do, so it is only logged.
/// </remarks>
internal sealed class PaymentRejectedConsumer(
    ILogger<PaymentRejectedConsumer> logger)
    : MessageConsumer<PaymentRejectedMessage>
{
    public const string QueueName = "orders.payment-rejected";

    public override string Queue => QueueName;

    public override string Exchange => MessagingTopology.PaymentsExchange;

    public override string RoutingKey => "payment.rejected";

    protected override async Task HandleAsync(
        PaymentRejectedMessage message,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        OrderId orderId = ParseOrderId(message.OrderId);
        RejectOrderPaymentCommand command = new(orderId);

        Result<OrderDto> result =
            await SendAsync(command, services, cancellationToken);

        if (!result.IsError)
        {
            logger.LogInformation(
                "Payment of order {OrderId} rejected: {Reason}",
                message.OrderId,
                message.Reason);
            return;
        }

        Error error = result.Errors[0];
        if (error.Code == Errors.Orders.NotFound.Code)
        {
            throw new PoisonMessageException(
                $"The order {message.OrderId} does not exist.");
        }

        logger.LogInformation(
            "Payment of order {OrderId} rejected, with nothing left to undo "
                + "({ErrorDescription})",
            message.OrderId,
            error.Description);
    }
}
