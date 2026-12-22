using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrderManagement.Infrastructure.Messaging;
using OrderManagement.Infrastructure.Persistence;
using RabbitMQ.Client;

namespace OrderManagement.Infrastructure.Outbox;

/// <summary>
///     The outbox relay: publishes the pending messages of the outbox to
///     RabbitMQ, oldest first, and marks each one as processed.
/// </summary>
/// <remarks>
///     Why a relay: the order and its message were saved in one
///     transaction, so the message exists if and only if the order does.
///     This worker only has to carry it to the broker, however long the
///     broker is down.
///     How a message counts as sent: publisher confirms. The broker answers
///     each publish once it has stored the message; only then is
///     <c>ProcessedAt</c> set.
///     What happens if the service stops between the confirm and the save:
///     the message is published again on the next start. That is why the
///     delivery is "at least once", and why the consumers have an inbox.
///     What happens if a message cannot be published (no queue is bound to
///     its routing key yet, the broker refused it): it stays pending, with
///     <c>Attempts</c>, <c>LastError</c> and the time of its next attempt.
///     The next messages of the same order wait behind it, so they are
///     never published out of order (an OrderCancelled before its
///     OrderConfirmed). The other orders are not affected.
///     With more than one instance of the API, two relays may publish the
///     same message: the inbox makes that harmless.
/// </remarks>
internal sealed class OutboxMessagePublisherWorker(
    RabbitMqConnection connection,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<OutboxMessagePublisherWorker> logger) : BackgroundService
{
    // How often the outbox is read when it is empty: an order reaches
    // the payment service within about a second.
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(1);

    // The wait after the broker fails, so one that is down is not flooded.
    private static readonly TimeSpan FailureDelay = TimeSpan.FromSeconds(5);

    // The waits of a message that failed on its own: 5, 10, 20 and then
    // always 30 seconds. Growing, so messages that stay stuck cost little;
    // and never long, so they leave soon after the cause is fixed.
    private static readonly TimeSpan FirstRetryDelay =
        TimeSpan.FromSeconds(5);

    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);

    private const int BatchSize = 50;

    private const int LastErrorMaxLength = 2000;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        IChannel? channel = null;

        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan wait;
            try
            {
                // A closed channel (the broker closed it after an error)
                // is replaced; a dropped connection is recovered by the
                // client library on its own.
                if (channel is { IsOpen: false })
                {
                    await DisposeAsync(channel);
                    channel = null;
                }

                channel ??= await OpenChannelAsync(stoppingToken);
                PublishOutcome outcome =
                    await PublishPendingAsync(channel, stoppingToken);

                wait = outcome switch
                {
                    PublishOutcome.MayHaveMore => TimeSpan.Zero,
                    PublishOutcome.BrokerFailed => FailureDelay,
                    _ => PollingInterval
                };
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "The outbox could not be published; trying again in "
                        + "{Delay}",
                    FailureDelay);

                // A new channel next time: this one may be broken.
                await DisposeAsync(channel);
                channel = null;
                wait = FailureDelay;
            }

            await DelayAsync(wait, stoppingToken);
        }

        await DisposeAsync(channel);
    }

    private async Task<IChannel> OpenChannelAsync(
        CancellationToken cancellationToken)
    {
        IConnection open = await connection.GetAsync(cancellationToken);

        // Tracking on: each BasicPublishAsync waits for the broker's
        // confirm, and throws if the broker refuses the message.
        CreateChannelOptions options = new(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);
        IChannel channel =
            await open.CreateChannelAsync(options, cancellationToken);

        // Declared here too: the exchange must exist before the first
        // publish, whichever service starts first.
        await channel.ExchangeDeclareAsync(
            MessagingTopology.OrdersExchange,
            ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);

        return channel;
    }

    private async Task<PublishOutcome> PublishPendingAsync(
        IChannel channel,
        CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        // Why the context, and not a repository: a repository gives the
        // Application the domain's aggregates. An outbox message is only a
        // row, with no business rules, that never leaves the Infrastructure.
        OrderManagementDbContext context = scope.ServiceProvider
            .GetRequiredService<OrderManagementDbContext>();

        List<OutboxMessage> pendingMessages =
            await FindPublishableAsync(context, cancellationToken);

        // Publishing a message frees the next one of its order, so after
        // any message the outbox is read again at once.
        PublishOutcome outcome = pendingMessages.Count > 0
            ? PublishOutcome.MayHaveMore
            : PublishOutcome.Done;

        foreach (OutboxMessage message in pendingMessages)
        {
            try
            {
                await PublishAsync(channel, message, cancellationToken);
                DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;
                message.ProcessedAt = utcNow;
            }
            catch (Exception exception)
                when (exception is not OperationCanceledException)
            {
                // Even if the broker is to blame: a message that makes the
                // broker close the channel must wait its turn too, or it
                // would be the first one again, forever.
                RecordFailure(message, exception);

                // The channel still works: only this message failed, and
                // the other orders go on.
                if (channel.IsOpen)
                {
                    continue;
                }

                outcome = PublishOutcome.BrokerFailed;
                break;
            }
        }

        // Saves the marks of the published ones and the failure, if any.
        // Not with the stopping token: a message already published should
        // be marked even while the service stops.
        // No Update call: EF tracks the rows it read, and turns what changed
        // in them (ProcessedAt, or the failure) into an UPDATE of each row.
        await context.SaveChangesAsync(CancellationToken.None);
        return outcome;
    }

    // The oldest pending message of each order, if its time has come.
    // Why only the oldest: the order's next messages must wait for it, or
    // they would be published out of order.
    // Why the messages waiting for their next attempt are left out: they
    // would fill the batch, and the other orders would wait behind them.
    private async Task<List<OutboxMessage>> FindPublishableAsync(
        OrderManagementDbContext context,
        CancellationToken cancellationToken)
    {
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

        // Served by the filtered indexes IX_OutboxMessages_Pending (the
        // oldest first) and IX_OutboxMessages_PendingByOrder (is there an
        // earlier one?).
        List<OutboxMessage> publishable = await context.OutboxMessages
            .Where(message => message.ProcessedAt == null
                && (message.NextAttemptAt == null
                    || message.NextAttemptAt <= utcNow)
                && !context.OutboxMessages.Any(
                    earlier => earlier.ProcessedAt == null
                        && earlier.OrderId == message.OrderId
                        && earlier.OccurredAt < message.OccurredAt))
            .OrderBy(message => message.OccurredAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        return publishable;
    }

    private static async Task PublishAsync(
        IChannel channel,
        OutboxMessage message,
        CancellationToken cancellationToken)
    {
        string routingKey = MessagingTopology.RoutingKeyOf(message.Type);
        byte[] body = Encoding.UTF8.GetBytes(message.Content);

        // The outbox id as MessageId: the consumers' inbox detects a
        // second delivery by it.
        // The column has no time zone: SQL Server gives the DateTime back as
        // Unspecified, and it is UTC.
        DateTime occurredAt =
            DateTime.SpecifyKind(message.OccurredAt, DateTimeKind.Utc);
        long unixSeconds =
            new DateTimeOffset(occurredAt).ToUnixTimeSeconds();
        BasicProperties properties = new()
        {
            MessageId = message.Id.ToString(),
            Type = message.Type,
            ContentType = "application/json",
            Timestamp = new AmqpTimestamp(unixSeconds),
            // Persistent: written to disk, so it survives a broker restart.
            DeliveryMode = DeliveryModes.Persistent
        };

        // mandatory: a message no queue would receive (its consumer never
        // started yet) is returned, and the publish fails, instead of the
        // broker dropping it in silence.
        await channel.BasicPublishAsync(
            MessagingTopology.OrdersExchange,
            routingKey,
            mandatory: true,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);
    }

    private void RecordFailure(OutboxMessage message, Exception exception)
    {
        message.Attempts++;
        string error = exception.ToString();
        message.LastError = error.Length > LastErrorMaxLength
            ? error[..LastErrorMaxLength]
            : error;

        TimeSpan delay = RetryDelayAfter(message.Attempts);
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;
        message.NextAttemptAt = utcNow + delay;

        logger.LogWarning(
            "Outbox message {MessageId} ({Type}) of order {OrderId} was not "
                + "published, attempt {Attempts}; it will be tried again in "
                + "{Delay}: {Error}",
            message.Id,
            message.Type,
            message.OrderId,
            message.Attempts,
            delay,
            exception.Message);
    }

    // Doubles after each failure, up to the maximum.
    private static TimeSpan RetryDelayAfter(int attempts)
    {
        double factor = Math.Pow(2, attempts - 1);
        double seconds = FirstRetryDelay.TotalSeconds * factor;
        double limited = Math.Min(seconds, MaxRetryDelay.TotalSeconds);
        TimeSpan delay = TimeSpan.FromSeconds(limited);
        return delay;
    }

    private static async Task DisposeAsync(IChannel? channel)
    {
        if (channel is not null)
        {
            await channel.DisposeAsync();
        }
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
            // Stopping: the loop ends.
        }
    }

    private enum PublishOutcome
    {
        // Nothing to publish now.
        Done,

        // Something was read: more may be waiting.
        MayHaveMore,

        // The broker closed the channel: the rest of the batch waits.
        BrokerFailed
    }
}
