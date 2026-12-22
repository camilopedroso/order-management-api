namespace OrderManagement.Infrastructure.Outbox;

/// <summary>
///     A row of <c>[Messaging].[OutboxMessages]</c>: a message waiting to be
///     published to RabbitMQ.
/// </summary>
/// <remarks>
///     What the outbox pattern is: the message is saved in the same
///     transaction as the change that caused it, in the same database.
///     Why: saving the order and then publishing to RabbitMQ are two steps;
///     a crash between them would lose the message, and the saga would
///     stop: the payment service would never hear of the order. With the
///     outbox, the message exists if, and only if, the change was committed.
///     Who publishes it: a background service (the relay) that reads the
///     pending rows, publishes them and marks them as processed. A crash
///     after the publish and before the mark publishes it again, so the
///     consumers must accept duplicates (the inbox, on their side).
/// </remarks>
internal sealed class OutboxMessage
{
    /// <summary>
    ///     The message id, sent with the message; the consumers' inbox uses
    ///     it to spot a duplicate.
    /// </summary>
    /// <remarks>
    ///     Why a version 7 Guid: it starts with the time, so new ids come
    ///     after the old ones (see the configuration for the index).
    /// </remarks>
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>
    ///     The message's name (OrderCreated); the relay uses it as the
    ///     RabbitMQ routing key.
    /// </summary>
    public required string Type { get; init; }

    /// <summary>
    ///     The order the message is about (ORD-10001). The relay publishes
    ///     the messages of one order in sequence; those of different orders
    ///     do not wait for each other.
    /// </summary>
    public required string OrderId { get; init; }

    /// <summary>The message in JSON, exactly as it will be published.</summary>
    public required string Content { get; init; }

    /// <summary>When the change that produced it was saved, in UTC.</summary>
    public DateTime OccurredAt { get; init; }

    /// <summary>When the relay published it; null while pending.</summary>
    public DateTime? ProcessedAt { get; set; }

    /// <summary>How many times the relay failed to publish it.</summary>
    public int Attempts { get; set; }

    /// <summary>
    ///     When the relay may try it again, in UTC; null before the first
    ///     failure.
    /// </summary>
    public DateTime? NextAttemptAt { get; set; }

    /// <summary>The last failure, kept for diagnosis.</summary>
    public string? LastError { get; set; }
}
