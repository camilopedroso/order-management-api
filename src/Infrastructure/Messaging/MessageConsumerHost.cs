using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrderManagement.Application.Common.Exceptions;
using OrderManagement.Infrastructure.Messaging.Inbox;
using OrderManagement.Infrastructure.Persistence;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace OrderManagement.Infrastructure.Messaging;

/// <summary>
///     Runs the consumers: declares their queues, receives their messages
///     and decides, for each one, between ack, retry and dead letter.
/// </summary>
/// <remarks>
///     The path of one message:
///     1. Duplicate? If the inbox already has (MessageId, queue), the
///        message had its effect before: ack, and nothing else.
///     2. The consumer runs in a DI scope of its own, like an HTTP request,
///        and the inbox row is saved in the same transaction as its change.
///     3. Ack only after the commit. If the service stops before the ack,
///        RabbitMQ delivers the message again, and step 1 catches it.
///     What happens on a failure:
///     - <see cref="PoisonMessageException"/> or invalid JSON: it would fail
///       every time, so it goes straight to the dead-letter queue.
///     - Anything else (the database down, a concurrency conflict): it waits
///       in a retry queue and comes back (see
///       <see cref="MessagingTopology.RetryDelays"/>); after the last
///       attempt, it goes to the dead-letter queue.
///     The copy is published, and confirmed by the broker, before the
///     original is acked: no message is lost between the two queues.
/// </remarks>
internal sealed class MessageConsumerHost(
    RabbitMqConnection connection,
    IEnumerable<IMessageConsumer> consumers,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<MessageConsumerHost> logger) : BackgroundService
{
    /// <summary>How many times the message has failed so far.</summary>
    public const string AttemptHeader = "x-attempt";

    /// <summary>
    ///     The last error, for whoever reads the dead-letter queue.
    /// </summary>
    public const string ErrorHeader = "x-error";

    // How many unacked messages a consumer holds at a time. They are still
    // handled one by one (the channel's default); the rest are already on
    // their way, so there is no pause between two messages.
    private const ushort PrefetchCount = 10;

    private const int ErrorHeaderMaxLength = 1000;

    private static readonly TimeSpan SetupRetryDelay = TimeSpan.FromSeconds(5);

    private readonly List<IChannel> _channels = [];

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await CloseChannelsAsync();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        List<IMessageConsumer> all = [.. consumers];

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await StartConsumersAsync(all, stoppingToken);

                // Started: from now on, RabbitMQ calls the consumers.
                return;
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "Could not start the consumers; trying again in {Delay}",
                    SetupRetryDelay);
                await CloseChannelsAsync();
            }

            await DelayAsync(SetupRetryDelay, stoppingToken);
        }
    }

    private async Task StartConsumersAsync(
        List<IMessageConsumer> all,
        CancellationToken cancellationToken)
    {
        IConnection open = await connection.GetAsync(cancellationToken);

        await using (IChannel setup =
            await open.CreateChannelAsync(cancellationToken: cancellationToken))
        {
            await MessagingTopology.DeclareAsync(
                setup, all, cancellationToken);
        }

        foreach (IMessageConsumer consumer in all)
        {
            // Confirms on: the copies sent to the retry and dead-letter
            // queues are confirmed by the broker before the original is
            // acked.
            CreateChannelOptions options = new(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true);
            IChannel channel =
                await open.CreateChannelAsync(options, cancellationToken);
            _channels.Add(channel);

            await channel.BasicQosAsync(
                prefetchSize: 0,
                prefetchCount: PrefetchCount,
                global: false,
                cancellationToken: cancellationToken);

            AsyncEventingBasicConsumer receiver = new(channel);
            receiver.ReceivedAsync += OnReceivedAsync;

            // autoAck false: the message stays in the queue until this
            // service says it is done with it.
            await channel.BasicConsumeAsync(
                consumer.Queue,
                autoAck: false,
                consumer: receiver,
                cancellationToken: cancellationToken);

            logger.LogInformation(
                "Consuming {Queue} ({Exchange}: {RoutingKey})",
                consumer.Queue,
                consumer.Exchange,
                consumer.RoutingKey);

            Task OnReceivedAsync(object sender, BasicDeliverEventArgs delivery)
            {
                Task handled = HandleDeliveryAsync(channel, consumer, delivery);
                return handled;
            }
        }
    }

    private async Task HandleDeliveryAsync(
        IChannel channel,
        IMessageConsumer consumer,
        BasicDeliverEventArgs delivery)
    {
        CancellationToken cancellationToken = delivery.CancellationToken;
        try
        {
            // The order of these two calls matters: a message is acknowledged
            // only when its work is saved, or it could be lost.
            // Handles the message and saves, or forwards a copy of it to the
            // retry or the dead-letter queue.
            await ConsumeOrForwardAsync(channel, consumer, delivery);

            // Sends the ack.
            await channel.BasicAckAsync(
                delivery.DeliveryTag,
                multiple: false,
                cancellationToken: cancellationToken);
        }
        catch (Exception exception)
        {
            // Not even the copy could be published (the channel closed, for
            // example). The message goes back to its queue, untouched.
            logger.LogError(
                exception,
                "Message {MessageId} of {Queue} could not be handled; it "
                    + "returns to the queue",
                delivery.BasicProperties.MessageId,
                consumer.Queue);
            await TryRequeueAsync(channel, delivery);
        }
    }

    private async Task ConsumeOrForwardAsync(
        IChannel channel,
        IMessageConsumer consumer,
        BasicDeliverEventArgs delivery)
    {
        int failedAttempts = ReadAttempts(delivery.BasicProperties);
        try
        {
            await ConsumeOnceAsync(consumer, delivery);
        }
        catch (Exception exception) when (IsPoison(exception))
        {
            await DeadLetterAsync(
                channel, consumer, delivery, failedAttempts, exception);
        }
        catch (Exception exception)
        {
            await RetryAsync(
                channel, consumer, delivery, failedAttempts, exception);
        }
    }

    private async Task ConsumeOnceAsync(
        IMessageConsumer consumer,
        BasicDeliverEventArgs delivery)
    {
        CancellationToken cancellationToken = delivery.CancellationToken;

        string? text = delivery.BasicProperties.MessageId;
        bool hasId = Guid.TryParse(text, out Guid messageId);
        if (!hasId)
        {
            throw new PoisonMessageException(
                "The message has no MessageId, so a duplicate of it could "
                    + "not be detected.");
        }

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        OrderManagementDbContext context = scope.ServiceProvider
            .GetRequiredService<OrderManagementDbContext>();

        // Deduplication (the inbox): the same message may arrive more than
        // once, always with the same MessageId. If this consumer has already
        // processed it, it is ignored.
        bool alreadyProcessed = await context.ProcessedMessages.AnyAsync(
            message => message.MessageId == messageId
                && message.Consumer == consumer.Queue,
            cancellationToken);
        if (alreadyProcessed)
        {
            LogDuplicate(messageId, consumer);
            return;
        }

        // Added to the context, not saved: the consumer's save (its unit
        // of work) saves it, in the same transaction as the change.
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;
        ProcessedMessage row = new()
        {
            MessageId = messageId,
            Consumer = consumer.Queue,
            ProcessedAt = utcNow
        };
        context.ProcessedMessages.Add(row);

        try
        {
            await consumer.ConsumeAsync(
                delivery.Body, scope.ServiceProvider, cancellationToken);

            // Still not saved: the message changed nothing (for example, a
            // payment for a cancelled order, which the consumer logged).
            // The row is saved alone, so it is not handled again.
            EntityState state = context.Entry(row).State;
            if (state == EntityState.Added)
            {
                await context.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            // Another delivery of the same message saved its row first;
            // this transaction, with its change, was rolled back.
            LogDuplicate(messageId, consumer);
        }
    }

    private async Task RetryAsync(
        IChannel channel,
        IMessageConsumer consumer,
        BasicDeliverEventArgs delivery,
        int failedAttempts,
        Exception exception)
    {
        int attempts = failedAttempts + 1;
        int maxRetries = MessagingTopology.RetryDelays.Count;
        if (attempts > maxRetries)
        {
            await DeadLetterAsync(
                channel, consumer, delivery, attempts, exception);
            return;
        }

        TimeSpan delay = MessagingTopology.RetryDelays[attempts - 1];
        logger.LogWarning(
            exception,
            "Message {MessageId} of {Queue} failed (attempt {Attempt} of "
                + "{MaxAttempts}); it will be tried again in {Delay}",
            delivery.BasicProperties.MessageId,
            consumer.Queue,
            attempts,
            maxRetries + 1,
            delay);

        string retryQueue =
            MessagingTopology.RetryQueueOf(consumer.Queue, attempts);
        await ForwardAsync(
            channel, retryQueue, delivery, attempts, exception.Message);
    }

    private async Task DeadLetterAsync(
        IChannel channel,
        IMessageConsumer consumer,
        BasicDeliverEventArgs delivery,
        int attempts,
        Exception exception)
    {
        string deadLetterQueue =
            MessagingTopology.DeadLetterQueueOf(consumer.Queue);

        // An Error: someone has to look at this message.
        logger.LogError(
            exception,
            "Message {MessageId} of {Queue} sent to {DeadLetterQueue}",
            delivery.BasicProperties.MessageId,
            consumer.Queue,
            deadLetterQueue);

        await ForwardAsync(
            channel, deadLetterQueue, delivery, attempts, exception.Message);
    }

    // Publishes a copy of the message straight to a queue, through the
    // default exchange (""), which routes by queue name.
    private static async Task ForwardAsync(
        IChannel channel,
        string queue,
        BasicDeliverEventArgs delivery,
        int attempts,
        string error)
    {
        IReadOnlyBasicProperties original = delivery.BasicProperties;
        string shortError = error.Length > ErrorHeaderMaxLength
            ? error[..ErrorHeaderMaxLength]
            : error;
        Dictionary<string, object?> headers = new()
        {
            [AttemptHeader] = attempts,
            [ErrorHeader] = shortError
        };
        BasicProperties properties = new()
        {
            MessageId = original.MessageId,
            Type = original.Type,
            ContentType = original.ContentType,
            Timestamp = original.Timestamp,
            DeliveryMode = DeliveryModes.Persistent,
            Headers = headers
        };

        // mandatory: if the queue is gone, the publish fails (and the
        // original is not acked), instead of the copy vanishing.
        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: queue,
            mandatory: true,
            basicProperties: properties,
            body: delivery.Body,
            cancellationToken: delivery.CancellationToken);
    }

    private async Task TryRequeueAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery)
    {
        try
        {
            await channel.BasicNackAsync(
                delivery.DeliveryTag, multiple: false, requeue: true);
        }
        catch (Exception exception)
        {
            // The channel is closed: RabbitMQ requeues every unacked
            // message of a closed channel on its own.
            logger.LogDebug(exception, "Could not nack the message");
        }
    }

    private async Task CloseChannelsAsync()
    {
        foreach (IChannel channel in _channels)
        {
            await channel.DisposeAsync();
        }

        _channels.Clear();
    }

    private void LogDuplicate(Guid messageId, IMessageConsumer consumer)
    {
        logger.LogInformation(
            "Message {MessageId} was already processed by {Queue}; ignored",
            messageId,
            consumer.Queue);
    }

    // The header comes back from the broker as an int (as it was sent),
    // but other senders may use a long.
    private static int ReadAttempts(IReadOnlyBasicProperties properties)
    {
        object? value = null;
        bool found = properties.Headers?.TryGetValue(AttemptHeader, out value)
            ?? false;
        if (!found)
        {
            return 0;
        }

        int attempts = value switch
        {
            int number => number,
            long number => (int)number,
            _ => 0
        };
        return attempts;
    }

    private static bool IsPoison(Exception exception)
    {
        bool poison = exception is PoisonMessageException
            or JsonException;
        return poison;
    }

    // A unique violation of the inbox's key, from either save: the unit of
    // work translates it; a direct SaveChanges does not.
    private static bool IsUniqueViolation(Exception exception)
    {
        if (exception is UniqueConstraintViolationException)
        {
            return true;
        }

        bool violation = exception is DbUpdateException update
            && update.InnerException is SqlException sqlException
            && SqlServerErrors.IsUniqueViolation(sqlException);
        return violation;
    }

    private static async Task DelayAsync(
        TimeSpan delay,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Stopping: the loop that called this one ends.
        }
    }
}
