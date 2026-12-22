using FluentAssertions;
using OrderManagement.WarehouseService.Outbox;
using OrderManagement.WarehouseService.Shipments;

namespace OrderManagement.WarehouseService.UnitTests;

/// <summary>
///     <c>OrderShipped</c> as the orders service reads it: this JSON shape
///     is the contract between the two services.
/// </summary>
public sealed class OutboxMessageFactoryTests
{
    private static readonly DateTime Now =
        new(2026, 11, 27, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_shipped_shipment_becomes_OrderShipped()
    {
        // Arrange
        Shipment shipment = Shipment.Prepare("ORD-10001", Now, TimeSpan.Zero);
        DateTime shippedAt = Now.AddSeconds(1);
        shipment.Ship(shippedAt);

        // Act
        OutboxMessage row = OutboxMessageFactory.Shipped(shipment);

        // Assert
        row.Type.Should().Be("OrderShipped");
        row.OrderId.Should().Be("ORD-10001");
        row.OccurredAt.Should().Be(shippedAt);
        row.ProcessedAt.Should().BeNull();
        row.Content.Should().Be("""{"orderId":"ORD-10001"}""");
    }

    [Fact]
    public void A_shipment_that_did_not_leave_has_no_message()
    {
        // Arrange
        Shipment shipment = Shipment.Prepare("ORD-10001", Now, TimeSpan.Zero);

        // Act
        Action create = () => OutboxMessageFactory.Shipped(shipment);

        // Assert
        create.Should().Throw<InvalidOperationException>();
    }
}
