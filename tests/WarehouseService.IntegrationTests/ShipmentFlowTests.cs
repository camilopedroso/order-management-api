using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OrderManagement.Tests.Shared;
using OrderManagement.WarehouseService.Messaging;
using OrderManagement.WarehouseService.Messaging.Consumers;
using OrderManagement.WarehouseService.Outbox;
using OrderManagement.WarehouseService.Persistence;
using OrderManagement.WarehouseService.Shipments;
using RabbitMQ.Client;

namespace OrderManagement.WarehouseService.IntegrationTests;

/// <summary>
///     The shipment of an order against a real SQL Server and a real
///     RabbitMQ: prepared on <c>order.confirmed</c>, shipped when ready,
///     stopped by <c>order.cancelled</c>.
/// </summary>
[Collection(ContainersCollection.Name)]
public sealed class ShipmentFlowTests(
    SqlServerFixture sqlServer,
    RabbitMqFixture rabbitMq) : IAsyncLifetime
{
    private const string OrderId = "ORD-10001";

    // Long enough that nothing leaves during the test.
    private static readonly TimeSpan NeverReady = TimeSpan.FromHours(1);

    private readonly List<WarehouseTestHost> _hosts = [];

    private string _sql = string.Empty;

    private string _rabbit = string.Empty;

    public async Task InitializeAsync()
    {
        _sql = sqlServer.CreateDatabaseConnectionString();
        _rabbit = await rabbitMq.CreateVirtualHostConnectionStringAsync();
    }

    public async Task DisposeAsync()
    {
        foreach (WarehouseTestHost host in _hosts)
        {
            await host.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_confirmed_order_is_shipped_when_ready()
    {
        // Arrange: ready at once.
        WarehouseTestHost host = await StartHostAsync(TimeSpan.Zero);
        string probe = await host.BindProbeQueueAsync("order.shipped");

        // Act
        await host.PublishAsync(
            "order.confirmed", Guid.CreateVersion7(), Message());
        BasicGetResult received = await host.GetAsync(probe);

        // Assert: the message, with the outbox id as MessageId.
        Shipment shipment = await SingleShipmentAsync(host);
        shipment.Status.Should().Be(ShipmentStatus.Shipped);
        shipment.ShippedAt.Should().NotBeNull();

        await using WarehouseDbContext context = host.CreateContext();
        OutboxMessage row = await context.OutboxMessages.SingleAsync();
        received.BasicProperties.MessageId.Should().Be(row.Id.ToString());
        received.BasicProperties.Type.Should().Be("OrderShipped");
        string body = Encoding.UTF8.GetString(received.Body.Span);
        body.Should().Be("""{"orderId":"ORD-10001"}""");
    }

    [Fact]
    public async Task A_cancel_during_preparation_stops_the_shipment()
    {
        // Arrange
        WarehouseTestHost host = await StartHostAsync(NeverReady);
        await host.PublishAsync(
            "order.confirmed", Guid.CreateVersion7(), Message());
        await WaitForStatusAsync(host, ShipmentStatus.Preparing);

        // Act
        await host.PublishAsync(
            "order.cancelled", Guid.CreateVersion7(), Message());
        await WaitForStatusAsync(host, ShipmentStatus.Cancelled);

        // Assert: nothing shipped, and nothing will be.
        Shipment shipment = await SingleShipmentAsync(host);
        shipment.CancelledAt.Should().NotBeNull();
        shipment.ShippedAt.Should().BeNull();
        await using WarehouseDbContext context = host.CreateContext();
        int messages = await context.OutboxMessages.CountAsync();
        messages.Should().Be(0);
    }

    [Fact]
    public async Task A_cancel_that_arrives_first_stops_a_late_confirmation()
    {
        // Arrange: the cancel overtakes the confirmation.
        WarehouseTestHost host = await StartHostAsync(TimeSpan.Zero);
        await host.PublishAsync(
            "order.cancelled", Guid.CreateVersion7(), Message());
        await WaitForStatusAsync(host, ShipmentStatus.Cancelled);

        // Act
        await host.PublishAsync(
            "order.confirmed", Guid.CreateVersion7(), Message());
        await WaitForLogAsync(host, LogLevel.Warning, "nothing to prepare");

        // Assert: still cancelled, never prepared.
        Shipment shipment = await SingleShipmentAsync(host);
        shipment.Status.Should().Be(ShipmentStatus.Cancelled);
        shipment.ReadyAt.Should().BeNull();
    }

    [Fact]
    public async Task A_cancel_after_shipping_asks_for_a_return()
    {
        // Arrange
        WarehouseTestHost host = await StartHostAsync(TimeSpan.Zero);
        await host.PublishAsync(
            "order.confirmed", Guid.CreateVersion7(), Message());
        await WaitForStatusAsync(host, ShipmentStatus.Shipped);

        // Act
        await host.PublishAsync(
            "order.cancelled", Guid.CreateVersion7(), Message());
        await WaitForLogAsync(
            host, LogLevel.Warning, "a return must be started");

        // Assert: the goods already left.
        Shipment shipment = await SingleShipmentAsync(host);
        shipment.Status.Should().Be(ShipmentStatus.Shipped);
        shipment.CancelledAt.Should().BeNull();
    }

    [Fact]
    public async Task The_same_confirmation_twice_prepares_once()
    {
        // Arrange
        WarehouseTestHost host = await StartHostAsync(NeverReady);
        Guid messageId = Guid.CreateVersion7();

        // Act: as an at-least-once delivery may do.
        await host.PublishAsync("order.confirmed", messageId, Message());
        await host.PublishAsync("order.confirmed", messageId, Message());
        await WaitForLogAsync(host, LogLevel.Information, "ignored");

        // Assert
        await using WarehouseDbContext context = host.CreateContext();
        int shipments = await context.Shipments.CountAsync();
        shipments.Should().Be(1);
        int processed = await context.ProcessedMessages.CountAsync();
        processed.Should().Be(1);
    }

    [Fact]
    public async Task A_message_without_an_order_id_goes_to_the_dlq()
    {
        // Arrange
        WarehouseTestHost host = await StartHostAsync(TimeSpan.Zero);
        var empty = new { orderId = "" };

        // Act
        await host.PublishAsync(
            "order.confirmed", Guid.CreateVersion7(), empty);
        string deadLetterQueue = MessagingTopology.DeadLetterQueueOf(
            OrderConfirmedConsumer.QueueName);
        BasicGetResult dead = await host.GetAsync(deadLetterQueue);

        // Assert: straight to the dead letters, without retries.
        dead.BasicProperties.Headers![MessageConsumerHost.AttemptHeader]
            .Should().Be(0);
        await using WarehouseDbContext context = host.CreateContext();
        int shipments = await context.Shipments.CountAsync();
        shipments.Should().Be(0);
    }

    private async Task<WarehouseTestHost> StartHostAsync(
        TimeSpan preparationTime)
    {
        WarehouseTestHost host = await WarehouseTestHost.CreateAsync(
            _sql, _rabbit, preparationTime);
        _hosts.Add(host);
        await host.StartAsync();
        return host;
    }

    private static object Message()
    {
        var message = new { OrderId };
        return message;
    }

    private static async Task<Shipment> SingleShipmentAsync(
        WarehouseTestHost host)
    {
        await using WarehouseDbContext context = host.CreateContext();
        Shipment shipment = await context.Shipments.SingleAsync();
        return shipment;
    }

    private static async Task WaitForStatusAsync(
        WarehouseTestHost host,
        ShipmentStatus status)
    {
        await WarehouseTestHost.WaitUntilAsync(HasStatusAsync);

        async Task<bool> HasStatusAsync()
        {
            await using WarehouseDbContext context = host.CreateContext();
            bool reached = await context.Shipments
                .AnyAsync(shipment => shipment.Status == status);
            return reached;
        }
    }

    private static async Task WaitForLogAsync(
        WarehouseTestHost host,
        LogLevel level,
        string text)
    {
        await WarehouseTestHost.WaitUntilAsync(HasLog);

        bool HasLog()
        {
            bool found = host.Logs.GetSnapshot()
                .Any(log => log.Level == level && log.Message.Contains(text));
            return found;
        }
    }
}
