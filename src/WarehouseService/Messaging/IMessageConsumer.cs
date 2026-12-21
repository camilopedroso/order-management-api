namespace OrderManagement.WarehouseService.Messaging;

/// <summary>
///     Reads one kind of message from its own queue.
/// </summary>
/// <remarks>
///     Where it is used: <see cref="MessageConsumerHost"/> declares the
///     queue, receives the messages and calls <see cref="ConsumeAsync"/>
///     once per message, inside a new DI scope. The host, not the consumer,
///     takes care of the inbox, the ack, the retries and the dead letters.
/// </remarks>
internal interface IMessageConsumer
{
    /// <summary>The consumer's queue; also its name in the inbox.</summary>
    string Queue { get; }

    /// <summary>
    ///     The exchange of the service that publishes the message.
    /// </summary>
    string Exchange { get; }

    /// <summary>The message type, as the routing key.</summary>
    string RoutingKey { get; }

    /// <summary>Applies one message.</summary>
    /// <exception cref="PoisonMessageException">
    ///     The message can never succeed: it goes to the dead-letter queue.
    /// </exception>
    /// <remarks>
    ///     Any other exception is taken as temporary, and the message is
    ///     tried again later.
    /// </remarks>
    Task ConsumeAsync(
        ReadOnlyMemory<byte> body,
        IServiceProvider services,
        CancellationToken cancellationToken);
}
