using Microsoft.Extensions.Logging;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Orders.Commands.ShipOrder;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Infrastructure.Messaging.Messages;

namespace OrderManagement.Infrastructure.Messaging.Consumers;

/// <summary>
///     <c>order.shipped</c>: the order becomes Shipped, and can no longer
///     be cancelled.
/// </summary>
/// <remarks>
///     Saga: step 5, the last one (see the remarks of <c>Order</c>).
///     What happens if the customer cancelled after the goods had left: the
///     order stays Cancelled, and the consumer logs a warning that a return
///     must be started; in a real system, it would publish a return request.
/// </remarks>
internal sealed class OrderShippedConsumer(
    ILogger<OrderShippedConsumer> logger)
    : MessageConsumer<OrderShippedMessage>
{
    public const string QueueName = "orders.order-shipped";

    public override string Queue => QueueName;

    public override string Exchange => MessagingTopology.WarehouseExchange;

    public override string RoutingKey => "order.shipped";

    protected override async Task HandleAsync(
        OrderShippedMessage message,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        OrderId orderId = ParseOrderId(message.OrderId);
        ShipOrderCommand command = new(orderId);

        Result<OrderDto> result =
            await SendAsync(command, services, cancellationToken);

        if (!result.IsError)
        {
            return;
        }

        Error error = result.Errors[0];
        if (error.Code == Errors.Orders.NotFound.Code)
        {
            throw new PoisonMessageException(
                $"The order {message.OrderId} does not exist.");
        }

        logger.LogWarning(
            "Order {OrderId} was shipped, but cannot be marked as shipped "
                + "({ErrorDescription}): a return must be started",
            message.OrderId,
            error.Description);
    }
}
