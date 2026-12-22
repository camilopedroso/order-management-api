using System.Text.Json;
using OrderManagement.WarehouseService.Messaging.Messages;
using OrderManagement.WarehouseService.Shipments;

namespace OrderManagement.WarehouseService.Outbox;

/// <summary>
///     Turns a shipment that left into the outbox row of its
///     <c>OrderShipped</c> message.
/// </summary>
/// <remarks>
///     Why the message is built at save time: the row then holds exactly
///     what will be published, in the same transaction as the shipment.
///     Where it is used: in <c>ShipmentDispatcher</c>.
/// </remarks>
internal static class OutboxMessageFactory
{
    // camelCase, as the orders service reads it.
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    /// <exception cref="InvalidOperationException">
    ///     The shipment did not leave: a bug of the caller.
    /// </exception>
    public static OutboxMessage Shipped(Shipment shipment)
    {
        if (shipment.Status != ShipmentStatus.Shipped)
        {
            throw new InvalidOperationException(
                $"The shipment of {shipment.OrderId} is {shipment.Status}, "
                    + "not Shipped.");
        }

        OrderShippedMessage message = new(shipment.OrderId);
        string content = JsonSerializer.Serialize(message, JsonOptions);
        OutboxMessage row = new()
        {
            Type = "OrderShipped",
            OrderId = shipment.OrderId,
            Content = content,
            OccurredAt = shipment.ShippedAt!.Value
        };

        return row;
    }
}
