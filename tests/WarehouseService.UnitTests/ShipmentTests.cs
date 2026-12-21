using FluentAssertions;
using OrderManagement.WarehouseService.Shipments;

namespace OrderManagement.WarehouseService.UnitTests;

public sealed class ShipmentTests
{
    private const string OrderId = "ORD-10001";

    private static readonly DateTime Now =
        new(2026, 11, 27, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Prepare_starts_preparing_until_the_ready_time()
    {
        // Act
        Shipment shipment =
            Shipment.Prepare(OrderId, Now, TimeSpan.FromSeconds(15));

        // Assert
        shipment.OrderId.Should().Be(OrderId);
        shipment.Status.Should().Be(ShipmentStatus.Preparing);
        shipment.CreatedAt.Should().Be(Now);
        shipment.ReadyAt.Should().Be(Now.AddSeconds(15));
        shipment.ShippedAt.Should().BeNull();
        shipment.CancelledAt.Should().BeNull();
    }

    [Fact]
    public void Ship_sets_the_status_and_the_time()
    {
        // Arrange
        Shipment shipment = Shipment.Prepare(OrderId, Now, TimeSpan.Zero);
        DateTime later = Now.AddMinutes(1);

        // Act
        shipment.Ship(later);

        // Assert
        shipment.Status.Should().Be(ShipmentStatus.Shipped);
        shipment.ShippedAt.Should().Be(later);
    }

    [Fact]
    public void Cancel_while_preparing_stops_the_shipment()
    {
        // Arrange
        Shipment shipment =
            Shipment.Prepare(OrderId, Now, TimeSpan.FromHours(1));

        // Act
        bool stopped = shipment.Cancel(Now);

        // Assert
        stopped.Should().BeTrue();
        shipment.Status.Should().Be(ShipmentStatus.Cancelled);
        shipment.CancelledAt.Should().Be(Now);
    }

    [Fact]
    public void Cancel_after_shipping_changes_nothing()
    {
        // Arrange
        Shipment shipment = Shipment.Prepare(OrderId, Now, TimeSpan.Zero);
        shipment.Ship(Now);

        // Act
        bool stopped = shipment.Cancel(Now);

        // Assert: too late; the goods already left.
        stopped.Should().BeFalse();
        shipment.Status.Should().Be(ShipmentStatus.Shipped);
        shipment.CancelledAt.Should().BeNull();
    }

    [Fact]
    public void A_shipment_cancelled_before_preparation_is_never_ready()
    {
        // Act
        Shipment shipment = Shipment.CancelledBeforePreparation(OrderId, Now);

        // Assert
        shipment.Status.Should().Be(ShipmentStatus.Cancelled);
        shipment.ReadyAt.Should().BeNull();
        shipment.CancelledAt.Should().Be(Now);
    }

    [Fact]
    public void A_cancelled_shipment_cannot_be_shipped()
    {
        // Arrange
        Shipment shipment = Shipment.CancelledBeforePreparation(OrderId, Now);

        // Act
        Action ship = () => shipment.Ship(Now);

        // Assert
        ship.Should().Throw<InvalidOperationException>();
    }
}
