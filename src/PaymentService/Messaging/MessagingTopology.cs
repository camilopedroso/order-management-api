using RabbitMQ.Client;

namespace OrderManagement.PaymentService.Messaging;

/// <summary>
///     The names of the exchanges, routing keys and queues, and the
///     declaration of the ones this service uses.
/// </summary>
/// <remarks>
///     How a message travels: a service publishes to its own topic exchange
///     (<c>orders</c>, <c>payments</c>, <c>warehouse</c>), with the message
///     type as the routing key (<c>order.created</c>). Each consumer has its
///     own queue, bound to the keys it reads. See docs/decisions.md.
///     Why each service declares what it uses: declaring is idempotent, so
///     whichever service starts first creates the exchange, and nobody
///     depends on the order in which the services start.
///     A copy of the orders service's class, adapted: the services share no
///     library (see docs/decisions.md).
/// </remarks>
internal static class MessagingTopology
{
    public const string OrdersExchange = "orders";

    public const string PaymentsExchange = "payments";

    /// <summary>
    ///     How long a failed message waits before each new attempt. After
    ///     the last one, it goes to the dead-letter queue.
    /// </summary>
    /// <remarks>
    ///     Why growing: a short failure (a deadlock, a busy row) passes in
    ///     seconds; a longer one (the database restarting) needs minutes,
    ///     and quick retries would only use up the attempts.
    /// </remarks>
    public static readonly IReadOnlyList<TimeSpan> RetryDelays =
    [
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2)
    ];

    // The routing key of each message type of the outbox.
    private static readonly Dictionary<string, string> RoutingKeys = new()
    {
        ["PaymentApproved"] = "payment.approved",
        ["PaymentRejected"] = "payment.rejected"
    };

    /// <summary>The routing key of a message type of the outbox.</summary>
    /// <exception cref="InvalidOperationException">
    ///     A type with no routing key: a message would be published where
    ///     nobody listens, so it fails loudly instead.
    /// </exception>
    public static string RoutingKeyOf(string messageType)
    {
        bool found = RoutingKeys.TryGetValue(messageType, out string? key);
        if (!found)
        {
            throw new InvalidOperationException(
                $"There is no routing key for the message '{messageType}'.");
        }

        return key!;
    }

    /// <summary>The wait queue of an attempt (1, 2, 3).</summary>
    public static string RetryQueueOf(string queue, int attempt)
    {
        string name = $"{queue}.retry.{attempt}";
        return name;
    }

    /// <summary>Where a message goes when it can no longer succeed.</summary>
    public static string DeadLetterQueueOf(string queue)
    {
        string name = $"{queue}.dlq";
        return name;
    }

    /// <summary>
    ///     Declares the exchanges this service uses (the one it reads from and
    ///     its own) and, for each consumer, its queue, its wait queues and its
    ///     dead-letter queue.
    /// </summary>
    public static async Task DeclareAsync(
        IChannel channel,
        IEnumerable<IMessageConsumer> consumers,
        CancellationToken cancellationToken)
    {
        string[] exchanges = [OrdersExchange, PaymentsExchange];
        foreach (string exchange in exchanges)
        {
            // Durable: the exchange survives a restart of the broker.
            await channel.ExchangeDeclareAsync(
                exchange,
                ExchangeType.Topic,
                durable: true,
                autoDelete: false,
                arguments: null,
                cancellationToken: cancellationToken);
        }

        foreach (IMessageConsumer consumer in consumers)
        {
            await DeclareQueuesAsync(channel, consumer, cancellationToken);
        }
    }

    private static async Task DeclareQueuesAsync(
        IChannel channel,
        IMessageConsumer consumer,
        CancellationToken cancellationToken)
    {
        await DeclareDurableQueueAsync(
            channel, consumer.Queue, arguments: null, cancellationToken);
        await channel.QueueBindAsync(
            consumer.Queue,
            consumer.Exchange,
            consumer.RoutingKey,
            arguments: null,
            cancellationToken: cancellationToken);

        for (int attempt = 1; attempt <= RetryDelays.Count; attempt++)
        {
            // Why a wait queue: RabbitMQ has no "deliver later". A message
            // sits here, with no consumer, until its time to live ends;
            // then the broker "dead-letters" it to the default exchange
            // (""), which routes it by name back to the consumer's queue.
            TimeSpan delay = RetryDelays[attempt - 1];
            long delayMs = (long)delay.TotalMilliseconds;
            Dictionary<string, object?> arguments = new()
            {
                ["x-message-ttl"] = delayMs,
                ["x-dead-letter-exchange"] = string.Empty,
                ["x-dead-letter-routing-key"] = consumer.Queue
            };

            string retryQueue = RetryQueueOf(consumer.Queue, attempt);
            await DeclareDurableQueueAsync(
                channel, retryQueue, arguments, cancellationToken);
        }

        string deadLetterQueue = DeadLetterQueueOf(consumer.Queue);
        await DeclareDurableQueueAsync(
            channel, deadLetterQueue, arguments: null, cancellationToken);
    }

    // Durable, not exclusive, never deleted on its own: the messages wait
    // for the consumer, even while the service is down.
    private static async Task DeclareDurableQueueAsync(
        IChannel channel,
        string queue,
        Dictionary<string, object?>? arguments,
        CancellationToken cancellationToken)
    {
        await channel.QueueDeclareAsync(
            queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: arguments,
            cancellationToken: cancellationToken);
    }
}
