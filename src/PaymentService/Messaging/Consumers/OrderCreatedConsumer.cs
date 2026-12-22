using Microsoft.EntityFrameworkCore;
using OrderManagement.PaymentService.Messaging.Messages;
using OrderManagement.PaymentService.Outbox;
using OrderManagement.PaymentService.Payments;
using OrderManagement.PaymentService.Persistence;
using OrderManagement.PaymentService.Simulation;

namespace OrderManagement.PaymentService.Messaging.Consumers;

/// <summary>
///     <c>order.created</c>: charges the order's total, and answers with
///     <c>payment.approved</c> or <c>payment.rejected</c>.
/// </summary>
/// <remarks>
///     Saga: step 2 (see the remarks of <c>Order</c>, in the orders
///     service).
///     Why the payment and its answer are saved together: the answer goes
///     to the outbox, in the same transaction as the payment (and as the
///     inbox row, added by <see cref="MessageConsumerHost"/>). Either all
///     three are saved or none is, so a charge is never saved without its
///     answer.
///     Deduplication, in three places, each one for a different case:
///     1. The inbox: the same message delivered twice.
///     2. The unique index on the order id: another message for an order
///        already charged.
///     3. The provider's idempotency key: a charge made by an attempt
///        that never committed.
///     What happens if the provider is down: the exception leaves nothing
///     saved, and the host tries the message again later.
/// </remarks>
internal sealed class OrderCreatedConsumer(
    PaymentSimulator provider,
    TimeProvider timeProvider,
    ILogger<OrderCreatedConsumer> logger)
    : MessageConsumer<OrderCreatedMessage>
{
    public const string QueueName = "payment.order-created";

    public override string Queue => QueueName;

    public override string Exchange => MessagingTopology.OrdersExchange;

    public override string RoutingKey => "order.created";

    protected override async Task HandleAsync(
        OrderCreatedMessage message,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        Validate(message);

        PaymentDbContext context =
            services.GetRequiredService<PaymentDbContext>();

        // The inbox already stops the same message from being handled
        // twice; this stops a second charge for the same order, whatever
        // message brought it. Served by the unique index on OrderId.
        bool alreadyCharged = await context.Payments.AnyAsync(
            payment => payment.OrderId == message.OrderId,
            cancellationToken);
        if (alreadyCharged)
        {
            logger.LogWarning(
                "Order {OrderId} already has a payment; the message is "
                    + "ignored",
                message.OrderId);
            return;
        }

        // Why the order id as the idempotency key: the check above only
        // sees what was committed. If this service stops after the charge
        // and before the commit, the message comes back and finds no
        // payment; the provider recognizes the key and does not charge
        // again. The order id is the same in every attempt, and an order
        // is charged once.
        // May throw PaymentProviderUnavailableException: nothing is
        // saved, and the message is tried again later.
        ChargeResult charge =
            provider.Charge(message.OrderId, message.TotalAmount);

        Payment payment = ToPayment(message, charge);
        context.Payments.Add(payment);

        OutboxMessage answer = OutboxMessageFactory.Create(payment);
        context.OutboxMessages.Add(answer);

        await context.SaveChangesAsync(cancellationToken);

        LogAnswer(payment);
    }

    // The orders service never sends an order without these fields; a
    // message that does would fail every time, so it goes straight to the
    // dead-letter queue.
    private static void Validate(OrderCreatedMessage message)
    {
        bool hasOrderId = !string.IsNullOrWhiteSpace(message.OrderId)
            && message.OrderId.Length <= Payment.OrderIdMaxLength;
        if (!hasOrderId)
        {
            throw new PoisonMessageException(
                $"'{message.OrderId}' is not a valid order id.");
        }

        bool hasCustomerId = !string.IsNullOrWhiteSpace(message.CustomerId)
            && message.CustomerId.Length <= Payment.CustomerIdMaxLength;
        if (!hasCustomerId)
        {
            throw new PoisonMessageException(
                $"The order {message.OrderId} has no valid customer id.");
        }

        if (message.TotalAmount <= 0)
        {
            throw new PoisonMessageException(
                $"The order {message.OrderId} has a total of "
                    + $"{message.TotalAmount}, which cannot be charged.");
        }
    }

    private Payment ToPayment(OrderCreatedMessage message, ChargeResult charge)
    {
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;
        PaymentStatus status = charge.IsApproved
            ? PaymentStatus.Approved
            : PaymentStatus.Rejected;

        Payment payment = new()
        {
            OrderId = message.OrderId,
            CustomerId = message.CustomerId,
            Amount = message.TotalAmount,
            Status = status,
            Reason = charge.Reason,
            ProcessedAt = utcNow
        };

        return payment;
    }

    private void LogAnswer(Payment payment)
    {
        if (payment.Status == PaymentStatus.Approved)
        {
            logger.LogInformation(
                "Payment of order {OrderId} approved ({Amount})",
                payment.OrderId,
                payment.Amount);
            return;
        }

        logger.LogInformation(
            "Payment of order {OrderId} rejected ({Amount}): {Reason}",
            payment.OrderId,
            payment.Amount,
            payment.Reason);
    }
}
