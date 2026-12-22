using Microsoft.EntityFrameworkCore;
using OrderManagement.WarehouseService.Messaging.Messages;
using OrderManagement.WarehouseService.Persistence;
using OrderManagement.WarehouseService.Shipments;

namespace OrderManagement.WarehouseService.Messaging.Consumers;

/// <summary>
///     <c>order.cancelled</c>: stops the order's shipment, if the goods
///     have not left yet.
/// </summary>
/// <remarks>
///     The three cases:
///     - Preparing: the shipment becomes Cancelled, and nothing leaves.
///     - No shipment yet (the order was cancelled while Pending, or the
///       cancel overtook the confirmation): a Cancelled shipment is
///       recorded, so a late confirmation prepares nothing.
///     - Already shipped: too late to stop it. The orders service already
///       refuses to cancel a Shipped order, so this happens only in a race;
///       a warning says a return must be started.
///     What happens if the dispatcher ships it at the same moment: one of
///     the two saves fails on the row version. If it is this one, the
///     message is tried again, and then finds the shipment Shipped.
/// </remarks>
internal sealed class OrderCancelledConsumer(
    TimeProvider timeProvider,
    ILogger<OrderCancelledConsumer> logger)
    : MessageConsumer<OrderCancelledMessage>
{
    public const string QueueName = "warehouse.order-cancelled";

    public override string Queue => QueueName;

    public override string Exchange => MessagingTopology.OrdersExchange;

    public override string RoutingKey => "order.cancelled";

    protected override async Task HandleAsync(
        OrderCancelledMessage message,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        RequireOrderId(message.OrderId);

        WarehouseDbContext context =
            services.GetRequiredService<WarehouseDbContext>();
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

        Shipment? shipment = await context.Shipments.SingleOrDefaultAsync(
            existing => existing.OrderId == message.OrderId,
            cancellationToken);

        if (shipment is null)
        {
            Shipment cancelled =
                Shipment.CancelledBeforePreparation(message.OrderId, utcNow);
            context.Shipments.Add(cancelled);
            await context.SaveNewShipmentAsync(cancellationToken);

            logger.LogInformation(
                "Order {OrderId} was cancelled before its shipment was "
                    + "prepared",
                message.OrderId);
            return;
        }

        bool stopped = shipment.Cancel(utcNow);
        if (stopped)
        {
            await context.SaveChangesAsync(cancellationToken);

            logger.LogInformation(
                "The shipment of order {OrderId} was cancelled while being "
                    + "prepared",
                message.OrderId);
            return;
        }

        if (shipment.Status == ShipmentStatus.Shipped)
        {
            logger.LogWarning(
                "Order {OrderId} was cancelled, but its goods already left: "
                    + "a return must be started",
                message.OrderId);
            return;
        }

        logger.LogInformation(
            "The shipment of order {OrderId} was already cancelled; ignored",
            message.OrderId);
    }
}
