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
///     <c>Attempts</c> and <c>LastError</c>, and the batch stops there. The
///     next messages wait behind it, so they are never published out of
///     order (an OrderCancelled before its OrderConfirmed).
///     With more than one instance of the API, two relays may publish the
///     same message: the inbox makes that harmless.
/// </remarks>
internal sealed class OutboxPublisher(
    RabbitMqConnection connection,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<OutboxPublisher> logger) : BackgroundService
{
    // How often the outbox is read when it is empty: an order reaches
    // the payment service within about a second.
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(1);

    // The wait after a failure, so a broker that is down is not flooded.
    private static readonly TimeSpan FailureDelay = TimeSpan.FromSeconds(5);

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

                // A full batch: there may be more, so no pause.
                wait = outcome switch
                {
                    PublishOutcome.FullBatch => TimeSpan.Zero,
                    PublishOutcome.Stopped => FailureDelay,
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
        OrderManagementDbContext context = scope.ServiceProvider
            .GetRequiredService<OrderManagementDbContext>();

        // Served by the filtered index IX_OutboxMessages_Pending.
        List<OutboxMessage> pending = await context.OutboxMessages
            .Where(message => message.ProcessedAt == null)
            .OrderBy(message => message.OccurredAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        PublishOutcome outcome = pending.Count == BatchSize
            ? PublishOutcome.FullBatch
            : PublishOutcome.Done;

        foreach (OutboxMessage message in pending)
        {
            try
            {
                await PublishAsync(channel, message, cancellationToken);
                DateTime now = timeProvider.GetUtcNow().UtcDateTime;
                message.ProcessedAt = now;
            }
            catch (Exception exception)
                when (exception is not OperationCanceledException)
            {
                RecordFailure(message, exception);
                outcome = PublishOutcome.Stopped;
                break;
            }
        }

        // Saves the marks of the published ones and the failure, if any.
        // Not with the stopping token: a message already published should
        // be marked even while the service stops.
        await context.SaveChangesAsync(CancellationToken.None);
        return outcome;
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

        logger.LogWarning(
            "Outbox message {MessageId} ({Type}) was not published, attempt "
                + "{Attempts}: {Error}",
            message.Id,
            message.Type,
            message.Attempts,
            exception.Message);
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
        // Fewer than a batch: the outbox is empty for now.
        Done,

        // A full batch: more may be waiting.
        FullBatch,

        // A message failed: the rest of the batch waits.
        Stopped
    }
}
