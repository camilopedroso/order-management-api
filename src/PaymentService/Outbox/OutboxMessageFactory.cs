using System.Text.Json;
using OrderManagement.PaymentService.Messaging.Messages;
using OrderManagement.PaymentService.Payments;

namespace OrderManagement.PaymentService.Outbox;

/// <summary>
///     Turns a payment into the outbox row of its answer:
///     <c>PaymentApproved</c> or <c>PaymentRejected</c>.
/// </summary>
/// <remarks>
///     Why the message is built at save time: the row then holds exactly
///     what will be published, in the same transaction as the payment.
///     Where it is used: in <c>OrderCreatedConsumer</c>.
/// </remarks>
internal static class OutboxMessageFactory
{
    // camelCase, as the orders service reads it.
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    public static OutboxMessage Create(Payment payment)
    {
        switch (payment.Status)
        {
            case PaymentStatus.Approved:
                {
                    PaymentApprovedMessage message = new(payment.OrderId);
                    OutboxMessage row = ToRow(
                        "PaymentApproved", message, payment);
                    return row;
                }
            case PaymentStatus.Rejected:
                {
                    PaymentRejectedMessage message =
                        new(payment.OrderId, payment.Reason!);
                    OutboxMessage row = ToRow(
                        "PaymentRejected", message, payment);
                    return row;
                }
            default:
                {
                    // Fails loudly: a payment without an answer would leave
                    // the order Pending forever, without a trace.
                    throw new NotSupportedException(
                        $"There is no message for the status "
                            + $"'{payment.Status}'.");
                }
        }
    }

    private static OutboxMessage ToRow<TMessage>(
        string type,
        TMessage message,
        Payment payment)
    {
        string content = JsonSerializer.Serialize(message, JsonOptions);
        OutboxMessage row = new()
        {
            Type = type,
            OrderId = payment.OrderId,
            Content = content,
            OccurredAt = payment.ProcessedAt
        };

        return row;
    }
}
