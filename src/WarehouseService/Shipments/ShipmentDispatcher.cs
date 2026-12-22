using Microsoft.EntityFrameworkCore;
using OrderManagement.WarehouseService.Outbox;
using OrderManagement.WarehouseService.Persistence;

namespace OrderManagement.WarehouseService.Shipments;

/// <summary>
///     Ships the shipments whose preparation is over: each one becomes
///     Shipped, and its <c>order.shipped</c> goes to the outbox, in the
///     same transaction.
/// </summary>
/// <remarks>
///     Why a worker that polls, and not a timer per order: the ready time
///     is in the database, so a restart loses nothing. A shipment whose
///     time passed while the service was down leaves on the next round.
///     Why one save per shipment: a conflict on one (the order was
///     cancelled at the same moment) must not stop the others.
///     With more than one instance, two dispatchers may pick the same
///     shipment: the row version lets only one of them ship it.
/// </remarks>
internal sealed class ShipmentDispatcher(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<ShipmentDispatcher> logger) : BackgroundService
{
    // How often the ready shipments are looked for: an order leaves at
    // most about a second after its ready time.
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(1);

    private const int BatchSize = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ShipReadyAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // The database is down, for example: the next round tries
                // again, and nothing was shipped without its message.
                logger.LogError(
                    exception, "The ready shipments could not be shipped");
            }

            await DelayAsync(PollingInterval, stoppingToken);
        }
    }

    private async Task ShipReadyAsync(CancellationToken cancellationToken)
    {
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;
        List<Guid> ready = await FindReadyAsync(utcNow, cancellationToken);

        foreach (Guid id in ready)
        {
            await ShipAsync(id, cancellationToken);
        }
    }

    // Served by the filtered index IX_Shipments_Preparing.
    private async Task<List<Guid>> FindReadyAsync(
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        WarehouseDbContext context = scope.ServiceProvider
            .GetRequiredService<WarehouseDbContext>();

        List<Guid> ready = await context.Shipments
            .Where(shipment => shipment.Status == ShipmentStatus.Preparing
                && shipment.ReadyAt <= utcNow)
            .OrderBy(shipment => shipment.ReadyAt)
            .Select(shipment => shipment.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        return ready;
    }

    // A scope, and so a context, per shipment: a failed save leaves
    // nothing behind for the next one.
    private async Task ShipAsync(Guid id, CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        WarehouseDbContext context = scope.ServiceProvider
            .GetRequiredService<WarehouseDbContext>();

        Shipment? shipment =
            await context.Shipments.FindAsync([id], cancellationToken);

        // Cancelled since it was found: nothing leaves.
        if (shipment is not { Status: ShipmentStatus.Preparing })
        {
            return;
        }

        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;
        shipment.Ship(utcNow);
        OutboxMessage message = OutboxMessageFactory.Shipped(shipment);
        context.OutboxMessages.Add(message);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The cancel (or another dispatcher) changed it first; the
            // next round reads it again and does what its status says.
            logger.LogInformation(
                "The shipment of order {OrderId} changed while being "
                    + "shipped; it will be read again",
                shipment.OrderId);
            return;
        }

        logger.LogInformation(
            "Order {OrderId} shipped", shipment.OrderId);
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
