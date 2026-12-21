namespace OrderManagement.WarehouseService.Messaging.Inbox;

/// <summary>
///     A row of the inbox: a message that a consumer already processed.
/// </summary>
/// <remarks>
///     Why: RabbitMQ delivers a message at least once. The same message
///     may arrive twice (the outbox of the sender published it again, or
///     the ack was lost), and the second one must change nothing.
///     How: the row is saved in the same transaction as the change the
///     message caused. Either both are saved or neither is, so a message
///     with a row here has had its effect, exactly once.
///     Where it is used: in <see cref="MessageConsumerHost"/>, which looks
///     for the row before calling the consumer and adds it before the save.
/// </remarks>
internal sealed class ProcessedMessage
{
    /// <summary>The message's id, set by the sender (its outbox id).</summary>
    public Guid MessageId { get; init; }

    /// <summary>
    ///     The consumer's queue. Part of the key: two consumers of the same
    ///     message each process it once.
    /// </summary>
    public required string Consumer { get; init; }

    public DateTime ProcessedAt { get; init; }
}
