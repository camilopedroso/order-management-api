using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using OrderManagement.PaymentService.Messaging;
using OrderManagement.PaymentService.Messaging.Consumers;
using OrderManagement.PaymentService.Outbox;
using OrderManagement.PaymentService.Payments;
using OrderManagement.PaymentService.Persistence;
using OrderManagement.PaymentService.Simulation;
using OrderManagement.Tests.Shared;
using RabbitMQ.Client;

namespace OrderManagement.PaymentService.IntegrationTests;

/// <summary>
///     The whole path of an <c>order.created</c> against a real SQL Server
///     and a real RabbitMQ: the payment saved, and the answer that reaches
///     the <c>payments</c> exchange.
/// </summary>
[Collection(ContainersCollection.Name)]
public sealed class OrderCreatedConsumerTests(
    SqlServerFixture sqlServer,
    RabbitMqFixture rabbitMq) : IAsyncLifetime
{
    private const string OrderId = "ORD-10001";

    private PaymentTestHost _host = null!;

    public async Task InitializeAsync()
    {
        string sql = sqlServer.CreateDatabaseConnectionString();
        string rabbit = await rabbitMq.CreateVirtualHostConnectionStringAsync();
        _host = await PaymentTestHost.CreateAsync(sql, rabbit);

        // The limit of the appsettings, so each test knows what to expect.
        SimulationSettings settings = new(1000.00m, 0.0);
        _host.Simulator.Change(settings);
    }

    public async Task DisposeAsync()
    {
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task An_order_within_the_limit_is_approved()
    {
        // Arrange
        string probe = await _host.BindProbeQueueAsync("payment.approved");
        await _host.StartAsync();

        // Act
        await _host.PublishOrderCreatedAsync(
            Guid.CreateVersion7(), OrderCreated(150.00m));
        BasicGetResult received = await _host.GetAsync(probe);

        // Assert: the answer, with the outbox id as MessageId.
        Payment payment = await SinglePaymentAsync();
        payment.Status.Should().Be(PaymentStatus.Approved);
        payment.Amount.Should().Be(150.00m);
        payment.CustomerId.Should().Be("CUST-1001");
        payment.Reason.Should().BeNull();

        OutboxMessage row = await SingleOutboxRowAsync();
        received.BasicProperties.MessageId.Should().Be(row.Id.ToString());
        received.BasicProperties.Type.Should().Be("PaymentApproved");
        string body = Encoding.UTF8.GetString(received.Body.Span);
        body.Should().Be("""{"orderId":"ORD-10001"}""");
    }

    [Fact]
    public async Task An_order_above_the_limit_is_rejected_with_the_reason()
    {
        // Arrange
        string probe = await _host.BindProbeQueueAsync("payment.rejected");
        await _host.StartAsync();

        // Act: one PROD-003 of the seed.
        await _host.PublishOrderCreatedAsync(
            Guid.CreateVersion7(), OrderCreated(1299.90m));
        BasicGetResult received = await _host.GetAsync(probe);

        // Assert
        Payment payment = await SinglePaymentAsync();
        payment.Status.Should().Be(PaymentStatus.Rejected);

        string body = Encoding.UTF8.GetString(received.Body.Span);
        using JsonDocument json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("orderId").GetString()
            .Should().Be(OrderId);
        json.RootElement.GetProperty("reason").GetString()
            .Should().Be("The amount 1299.90 is above the limit of 1000.00.");
    }

    [Fact]
    public async Task The_same_message_twice_charges_once()
    {
        // Arrange
        await _host.BindProbeQueueAsync("payment.approved");
        await _host.StartAsync();
        Guid messageId = Guid.CreateVersion7();

        // Act: as an at-least-once delivery may do.
        await _host.PublishOrderCreatedAsync(messageId, OrderCreated(150.00m));
        await _host.PublishOrderCreatedAsync(messageId, OrderCreated(150.00m));
        await PaymentTestHost.WaitUntilAsync(SecondIsIgnored);

        // Assert
        await using PaymentDbContext context = _host.CreateContext();
        int payments = await context.Payments.CountAsync();
        payments.Should().Be(1);
        int answers = await context.OutboxMessages.CountAsync();
        answers.Should().Be(1);
        int processed = await context.ProcessedMessages.CountAsync();
        processed.Should().Be(1);

        bool SecondIsIgnored()
        {
            bool ignored = _host.Logs.GetSnapshot()
                .Any(log => log.Message.Contains("already processed"));
            return ignored;
        }
    }

    [Fact]
    public async Task A_second_message_for_the_same_order_charges_once()
    {
        // Arrange
        await _host.BindProbeQueueAsync("payment.approved");
        await _host.StartAsync();

        // Act: two messages with different ids, for the same order.
        await _host.PublishOrderCreatedAsync(
            Guid.CreateVersion7(), OrderCreated(150.00m));
        await _host.PublishOrderCreatedAsync(
            Guid.CreateVersion7(), OrderCreated(150.00m));
        await PaymentTestHost.WaitUntilAsync(SecondIsIgnored);

        // Assert: one payment, but both messages are in the inbox.
        await using PaymentDbContext context = _host.CreateContext();
        int payments = await context.Payments.CountAsync();
        payments.Should().Be(1);
        int answers = await context.OutboxMessages.CountAsync();
        answers.Should().Be(1);
        int processed = await context.ProcessedMessages.CountAsync();
        processed.Should().Be(2);

        bool SecondIsIgnored()
        {
            bool ignored = _host.Logs.GetSnapshot()
                .Any(log => log.Message.Contains("already has a payment"));
            return ignored;
        }
    }

    [Fact]
    public async Task A_charge_whose_commit_was_lost_is_not_made_again()
    {
        // Arrange: the first attempt charged the order, and the service
        // stopped before the commit, so the database knows nothing of it.
        // The limit has changed since then, so a second charge would show: it
        // would be rejected.
        ChargeResult lost = _host.Simulator.Charge(OrderId, 150.00m);
        lost.IsApproved.Should().BeTrue();
        _host.Simulator.Change(new(0.00m, 0.0));
        string probe = await _host.BindProbeQueueAsync("payment.approved");
        await _host.StartAsync();

        // Act: the message is delivered again.
        await _host.PublishOrderCreatedAsync(
            Guid.CreateVersion7(), OrderCreated(150.00m));
        await _host.GetAsync(probe);

        // Assert: the answer of the first charge.
        Payment payment = await SinglePaymentAsync();
        payment.Status.Should().Be(PaymentStatus.Approved);
    }

    [Fact]
    public async Task A_provider_down_sends_the_message_to_retry()
    {
        // Arrange: every charge fails as if the provider were down.
        _host.Simulator.Change(new(null, 1.0));
        await _host.StartAsync();

        // Act
        await _host.PublishOrderCreatedAsync(
            Guid.CreateVersion7(), OrderCreated(150.00m));
        string retryQueue = MessagingTopology.RetryQueueOf(
            OrderCreatedConsumer.QueueName, attempt: 1);
        BasicGetResult retried = await _host.GetAsync(retryQueue);

        // Assert: first attempt counted, with the reason, nothing saved.
        IDictionary<string, object?> headers =
            retried.BasicProperties.Headers!;
        headers[MessageConsumerHost.AttemptHeader].Should().Be(1);
        byte[] error = (byte[])headers[MessageConsumerHost.ErrorHeader]!;
        Encoding.UTF8.GetString(error).Should().Contain("unavailable");

        await using PaymentDbContext context = _host.CreateContext();
        int payments = await context.Payments.CountAsync();
        payments.Should().Be(0);
        int answers = await context.OutboxMessages.CountAsync();
        answers.Should().Be(0);
    }

    [Fact]
    public async Task A_message_that_can_never_succeed_goes_to_the_dlq()
    {
        // Arrange
        await _host.StartAsync();

        // Act: a total of zero cannot be charged, however often it is
        // tried.
        await _host.PublishOrderCreatedAsync(
            Guid.CreateVersion7(), OrderCreated(0.00m));
        string deadLetterQueue = MessagingTopology.DeadLetterQueueOf(
            OrderCreatedConsumer.QueueName);
        BasicGetResult dead = await _host.GetAsync(deadLetterQueue);

        // Assert: straight to the dead letters, without retries.
        dead.BasicProperties.Headers![MessageConsumerHost.AttemptHeader]
            .Should().Be(0);
        await using PaymentDbContext context = _host.CreateContext();
        int payments = await context.Payments.CountAsync();
        payments.Should().Be(0);
    }

    private static object OrderCreated(decimal totalAmount)
    {
        var message = new
        {
            OrderId,
            CustomerId = "CUST-1001",
            TotalAmount = totalAmount
        };

        return message;
    }

    private async Task<Payment> SinglePaymentAsync()
    {
        await using PaymentDbContext context = _host.CreateContext();
        Payment payment = await context.Payments.SingleAsync();
        return payment;
    }

    private async Task<OutboxMessage> SingleOutboxRowAsync()
    {
        await using PaymentDbContext context = _host.CreateContext();
        OutboxMessage row = await context.OutboxMessages.SingleAsync();
        return row;
    }
}
