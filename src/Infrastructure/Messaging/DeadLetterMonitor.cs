using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace OrderManagement.Infrastructure.Messaging;

/// <summary>
///     Raises an alert when messages arrive in the dead-letter queues of
///     this service.
/// </summary>
/// <remarks>
///     Why: a dead-letter queue only helps if someone knows it has
///     something in it. Nothing else reads these queues.
///     What the alert is: a Critical log, with the queue and how many
///     messages it holds. In production, the log platform would turn it into
///     a notification for whoever is on call.
///     When it is raised: when the count grows, and once after a restart if
///     the queue is not empty. Not at every check, or the alert would
///     become noise that everybody ignores.
/// </remarks>
internal sealed class DeadLetterMonitor(
    RabbitMqConnection connection,
    IEnumerable<IMessageConsumer> consumers,
    ILogger<DeadLetterMonitor> logger) : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(10);

    // How many messages each queue held at the last check.
    private readonly Dictionary<string, uint> _lastCounts = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Waits first: at startup, the consumers are still declaring
            // the queues.
            await DelayAsync(CheckInterval, stoppingToken);

            try
            {
                await CheckAllAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // RabbitMQ is down, for example: the next round tries again.
                logger.LogWarning(
                    exception, "The dead-letter queues could not be checked");
            }
        }
    }

    private async Task CheckAllAsync(CancellationToken cancellationToken)
    {
        IConnection open = await connection.GetAsync(cancellationToken);

        // A channel per round: asking about a queue that does not exist
        // closes the channel, and the next round needs a working one.
        await using IChannel channel = await open.CreateChannelAsync(
            cancellationToken: cancellationToken);

        foreach (IMessageConsumer consumer in consumers)
        {
            string queue = MessagingTopology.DeadLetterQueueOf(consumer.Queue);
            uint count =
                await channel.MessageCountAsync(queue, cancellationToken);
            AlertIfGrown(queue, count);
        }
    }

    private void AlertIfGrown(string queue, uint count)
    {
        uint last = _lastCounts.GetValueOrDefault(queue);
        _lastCounts[queue] = count;

        if (count > last)
        {
            logger.LogCritical(
                "ALERT: {Count} message(s) in {DeadLetterQueue} need "
                    + "attention; the x-error header of each one says why",
                count,
                queue);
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
}
