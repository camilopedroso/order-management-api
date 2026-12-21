using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Application.Orders;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Infrastructure.Messaging;

/// <summary>
///     The base of the consumers: reads the JSON into
///     <typeparamref name="TMessage"/> and passes it on.
/// </summary>
internal abstract class MessageConsumer<TMessage> : IMessageConsumer
    where TMessage : class
{
    // camelCase, like the messages this service publishes.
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
    ///     Sends a command to its handler, resolved from the message's scope
    ///     with its decorators (logging, validation), as a controller would.
    /// </summary>
    protected static async Task<Result<OrderDto>> SendAsync<TCommand>(
        TCommand command,
        IServiceProvider services,
        CancellationToken cancellationToken)
        where TCommand : IRequest<Result<OrderDto>>
    {
        IRequestHandler<TCommand, Result<OrderDto>> handler = services
            .GetRequiredService<IRequestHandler<TCommand, Result<OrderDto>>>();
        Result<OrderDto> result =
            await handler.Handle(command, cancellationToken);
        return result;
    }

    protected static OrderId ParseOrderId(string text)
    {
        bool parsed = OrderId.TryParse(text, out OrderId? id);
        if (!parsed)
        {
            throw new PoisonMessageException(
                $"'{text}' is not an order id.");
        }

        return id!;
    }
}
