using System.Text.Json;
using OrderManagement.WarehouseService.Shipments;

namespace OrderManagement.WarehouseService.Messaging;

/// <summary>
///     The base of the consumers: reads the JSON into
///     <typeparamref name="TMessage"/> and passes it on.
/// </summary>
internal abstract class MessageConsumer<TMessage> : IMessageConsumer
    where TMessage : class
{
    // camelCase, like the messages the orders service publishes.
    // Why the two Respect options: without them, a missing "orderId" would
    // arrive as null in a non-nullable string. With them, it is a
    // JsonException, and the message goes to the dead-letter queue.
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true
        };

    public abstract string Queue { get; }

    public abstract string Exchange { get; }

    public abstract string RoutingKey { get; }

    public async Task ConsumeAsync(
        ReadOnlyMemory<byte> body,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        TMessage? message =
            JsonSerializer.Deserialize<TMessage>(body.Span, JsonOptions);
        if (message is null)
        {
            throw new PoisonMessageException("The message is empty (null).");
        }

        await HandleAsync(message, services, cancellationToken);
    }

    protected abstract Task HandleAsync(
        TMessage message,
        IServiceProvider services,
        CancellationToken cancellationToken);

    /// <summary>
    ///     Refuses an order id that could never be stored: the orders
    ///     service never sends one, so it goes to the dead-letter queue.
    /// </summary>
    protected static void RequireOrderId(string orderId)
    {
        bool valid = !string.IsNullOrWhiteSpace(orderId)
            && orderId.Length <= Shipment.OrderIdMaxLength;
        if (!valid)
        {
            throw new PoisonMessageException(
                $"'{orderId}' is not a valid order id.");
        }
    }
}
