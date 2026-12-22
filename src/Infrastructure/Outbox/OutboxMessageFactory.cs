using System.Text.Json;
using OrderManagement.Domain.Common.Models;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.OrderAggregate.Events;
using OrderManagement.Infrastructure.Outbox.Messages;

namespace OrderManagement.Infrastructure.Outbox;

/// <summary>
///     Turns a domain event into the outbox row of the message that other
///     services will receive.
/// </summary>
/// <remarks>
///     Why the message is built here, at save time, and not by the relay:
///     the row then holds exactly what will be published. A change to a
///     domain event after the row was saved cannot alter a message that is
///     still waiting.
///     Where it is used: in the <c>UnitOfWork</c>, for each event raised by
///     the aggregates being saved.
/// </remarks>
internal static class OutboxMessageFactory
{
    // camelCase, as most consumers of JSON expect.
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    public static OutboxMessage Create(
        IDomainEvent domainEvent,
        DateTime occurredAt)
    {
        switch (domainEvent)
        {
            case OrderCreatedDomainEvent created:
                {
                    string orderId = FormatOrderId(created.OrderId);
                    OrderCreatedMessage message = new(
                        orderId, created.CustomerId, created.TotalAmount);
                    OutboxMessage row = ToRow(
                        "OrderCreated", orderId, message, occurredAt);
                    return row;
                }
            case OrderConfirmedDomainEvent confirmed:
                {
                    string orderId = FormatOrderId(confirmed.OrderId);
                    OrderConfirmedMessage message = new(orderId);
                    OutboxMessage row = ToRow(
                        "OrderConfirmed", orderId, message, occurredAt);
                    return row;
                }
            case OrderCancelledDomainEvent cancelled:
                {
                    string orderId = FormatOrderId(cancelled.OrderId);
                    OrderCancelledMessage message = new(orderId);
                    OutboxMessage row = ToRow(
                        "OrderCancelled", orderId, message, occurredAt);
                    return row;
                }
            default:
                {
                    // Fails loudly: an event without a message would vanish in
                    // silence, and the saga would stop without a trace.
                    string typeName = domainEvent.GetType().Name;
                    throw new NotSupportedException(
                        $"There is no message for the event '{typeName}'.");
                }
        }
    }

    private static string FormatOrderId(long number)
    {
        OrderId id = OrderId.FromNumber(number);
        string formatted = id.ToString();
        return formatted;
    }

    private static OutboxMessage ToRow<TMessage>(
        string type,
        string orderId,
        TMessage message,
        DateTime occurredAt)
    {
        string content = JsonSerializer.Serialize(message, JsonOptions);
        OutboxMessage row = new()
        {
            Type = type,
            OrderId = orderId,
            Content = content,
            OccurredAt = occurredAt
        };

        return row;
    }
}
