using Microsoft.EntityFrameworkCore;
using OrderManagement.WarehouseService.Messaging.Messages;
using OrderManagement.WarehouseService.Persistence;
using OrderManagement.WarehouseService.Shipments;
using OrderManagement.WarehouseService.Simulation;

namespace OrderManagement.WarehouseService.Messaging.Consumers;

/// <summary>
///     <c>order.confirmed</c>: starts preparing the order's shipment.
/// </summary>
/// <remarks>
///     Saga: step 4 (see the remarks of <c>Order</c>, in the orders
///     service). This consumer only records the shipment as Preparing; the
///     <see cref="ShipmentDispatcher"/> ships it when it is ready.
///     Why two steps, instead of shipping at once: a real warehouse takes
///     time to pick and pack, and during that time the customer may still
///     cancel.
///     What happens if the order already has a shipment (a cancel that
///     arrived first, or a second confirmation): nothing; it is logged.
/// </remarks>
internal sealed class OrderConfirmedConsumer(
    SimulationSettings settings,
    TimeProvider timeProvider,
    ILogger<OrderConfirmedConsumer> logger)
    : MessageConsumer<OrderConfirmedMessage>
{
    public const string QueueName = "warehouse.order-confirmed";

    public override string Queue => QueueName;

    public override string Exchange => MessagingTopology.OrdersExchange;

    public override string RoutingKey => "order.confirmed";

    protected override async Task HandleAsync(
        OrderConfirmedMessage message,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        RequireOrderId(message.OrderId);

        WarehouseDbContext context =
            services.GetRequiredService<WarehouseDbContext>();

        // Served by the unique index on OrderId.
        Shipment? existing = await context.Shipments.SingleOrDefaultAsync(
            shipment => shipment.OrderId == message.OrderId,
            cancellationToken);
        if (existing is not null)
        {
            logger.LogWarning(
                "Order {OrderId} was confirmed, but its shipment is already "
                    + "{Status}; nothing to prepare",
                message.OrderId,
                existing.Status);
            return;
        }

        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;
        Shipment prepared =
            Shipment.Prepare(message.OrderId, utcNow, settings.PreparationTime);
        context.Shipments.Add(prepared);

        // With the inbox row, added by the host: one transaction.
        await context.SaveNewShipmentAsync(cancellationToken);

        logger.LogInformation(
            "Preparing the shipment of order {OrderId}; ready at {ReadyAt}",
            prepared.OrderId,
            prepared.ReadyAt);
    }
}
