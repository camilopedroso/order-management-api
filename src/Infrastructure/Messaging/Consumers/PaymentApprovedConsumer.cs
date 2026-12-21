using Microsoft.Extensions.Logging;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Orders.Commands.ApproveOrderPayment;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Infrastructure.Messaging.Messages;

namespace OrderManagement.Infrastructure.Messaging.Consumers;

/// <summary>
///     <c>payment.approved</c>: the order becomes Confirmed, and its
///     <c>OrderConfirmed</c> goes to the warehouse through the outbox.
/// </summary>
/// <remarks>
///     Saga: step 3a (see the remarks of <c>Order</c>).
///     What happens if the customer cancelled while the payment was being
///     processed: the order cannot be confirmed any more, and the money was
///     already taken. The consumer logs a warning that the payment must be
///     refunded; in a real system, it would publish a refund request.
/// </remarks>
internal sealed class PaymentApprovedConsumer(
    ILogger<PaymentApprovedConsumer> logger)
    : MessageConsumer<PaymentApprovedMessage>
{
    public const string QueueName = "orders.payment-approved";

    public override string Queue => QueueName;

    public override string Exchange => MessagingTopology.PaymentsExchange;

    public override string RoutingKey => "payment.approved";

    protected override async Task HandleAsync(
        PaymentApprovedMessage message,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        OrderId orderId = ParseOrderId(message.OrderId);
        ApproveOrderPaymentCommand command = new(orderId);

        Result<OrderDto> result =
            await SendAsync(command, services, cancellationToken);

        if (!result.IsError)
        {
            return;
        }

        Error error = result.Errors[0];
        if (error.Code == Errors.Orders.NotFound.Code)
        {
            throw new PoisonMessageException(
                $"The order {message.OrderId} does not exist.");
        }

        // Done, and not retried: trying again would fail the same way.
        logger.LogWarning(
            "Payment approved for order {OrderId}, which cannot be confirmed "
                + "({ErrorDescription}): the payment must be refunded",
            message.OrderId,
            error.Description);
    }
}
