using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using OrderManagement.Application.Common.Exceptions;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Orders.Commands.ApproveOrderPayment;
using OrderManagement.Application.Orders.Commands.CancelOrder;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Infrastructure.Messaging;
using OrderManagement.Infrastructure.Messaging.Consumers;
using OrderManagement.Infrastructure.Messaging.Messages;
using OrderManagement.Infrastructure.Outbox;
using OrderManagement.Infrastructure.Persistence;
using OrderManagement.Tests.Shared;
using RabbitMQ.Client;

namespace OrderManagement.Infrastructure.IntegrationTests.Messaging;

/// <summary>
///     The outbox relay and the consumers against a real SQL Server and a
///     real RabbitMQ: what reaches the broker, and what each message does
///     to the order.
/// </summary>
[Collection(ContainersCollection.Name)]
public sealed class MessagingTests(
    SqlServerFixture sqlServer,
    RabbitMqFixture rabbitMq) : IAsyncLifetime
{
    private const string ProductId = "TEST-001";

    private readonly TestDatabase _database = new(sqlServer);

    private string _rabbitMqConnectionString = string.Empty;

    public async Task InitializeAsync()
    {
        await _database.CreateAsync();
        await _database.AddProductAsync(ProductId, 50.00m, 10);
        _rabbitMqConnectionString =
            await rabbitMq.CreateVirtualHostConnectionStringAsync();
    }

    public async Task DisposeAsync()
    {
        await _database.DeleteAsync();
    }

    [Fact]
    public async Task Relay_publishes_a_pending_message_and_marks_it()
    {
        // Arrange: a new order leaves an OrderCreated in the outbox.
        OrderId orderId = await PlaceOrderAsync();
        await using MessagingTestHost host = await CreateHostAsync();
        string probe = await host.BindProbeQueueAsync(
            MessagingTopology.OrdersExchange, "order.created");

        // Act
        await host.StartWorkersAsync();
        BasicGetResult received = await host.GetAsync(probe);

        // Assert: the outbox id travels as MessageId, for the inbox.
        OutboxMessage row = await SingleOutboxRowAsync("OrderCreated");
        received.BasicProperties.MessageId.Should().Be(row.Id.ToString());
        received.BasicProperties.Type.Should().Be("OrderCreated");
        string body = Encoding.UTF8.GetString(received.Body.Span);
        using JsonDocument json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("orderId").GetString()
            .Should().Be(orderId.ToString());

        await MessagingTestHost.WaitUntilAsync(IsMarkedAsync);

        async Task<bool> IsMarkedAsync()
        {
            OutboxMessage current = await SingleOutboxRowAsync("OrderCreated");
            bool marked = current.ProcessedAt is not null;
            return marked;
        }
    }

    [Fact]
    public async Task Relay_keeps_a_message_no_queue_would_receive()
    {
        // Arrange: no queue is bound to order.created.
        await PlaceOrderAsync();
        await using MessagingTestHost host = await CreateHostAsync();

        // Act
        await host.StartWorkersAsync();
        await MessagingTestHost.WaitUntilAsync(HasFailedAsync);

        // Assert: still pending, with the reason, and never lost.
        OutboxMessage row = await SingleOutboxRowAsync("OrderCreated");
        row.ProcessedAt.Should().BeNull();
        row.LastError.Should().NotBeNullOrEmpty();

        async Task<bool> HasFailedAsync()
        {
            OutboxMessage current = await SingleOutboxRowAsync("OrderCreated");
            bool failed = current.Attempts > 0;
            return failed;
        }
    }

    [Fact]
    public async Task Relay_goes_on_past_the_stuck_messages_of_other_orders()
    {
        // Arrange: more stuck messages than a batch holds (50), all older
        // than the new order's. No queue is bound to order.confirmed, as
        // when the warehouse service was never started.
        await AddStuckConfirmationsAsync(count: 60);
        OrderId orderId = await PlaceOrderAsync();
        await using MessagingTestHost host = await CreateHostAsync();
        string probe = await host.BindProbeQueueAsync(
            MessagingTopology.OrdersExchange, "order.created");

        // Act
        await host.StartWorkersAsync();
        BasicGetResult received = await host.GetAsync(probe);

        // Assert: the new order got through; the others still wait.
        string body = Encoding.UTF8.GetString(received.Body.Span);
        body.Should().Contain(orderId.ToString());
        int confirmations = await CountPendingRowsAsync("OrderConfirmed");
        confirmations.Should().Be(60);
    }

    [Fact]
    public async Task Relay_never_publishes_an_order_out_of_sequence()
    {
        // Arrange: an order confirmed and then cancelled. Only the cancel
        // has a queue, so the relay could publish it first.
        const string orderId = "ORD-20001";
        DateTime confirmedAt = TestDatabase.Now.UtcDateTime;
        DateTime cancelledAt = confirmedAt.AddSeconds(1);
        OutboxMessage confirmed =
            CreateRow("OrderConfirmed", orderId, confirmedAt);
        OutboxMessage cancelled =
            CreateRow("OrderCancelled", orderId, cancelledAt);
        await AddOutboxRowsAsync([confirmed, cancelled]);
        await using MessagingTestHost host = await CreateHostAsync();
        string cancels = await host.BindProbeQueueAsync(
            MessagingTopology.OrdersExchange, "order.cancelled");

        // Act: two failures, so the relay had its chances to skip ahead.
        await host.StartWorkersAsync();
        await MessagingTestHost.WaitUntilAsync(HasFailedTwiceAsync);
        OutboxMessage waiting = await SingleOutboxRowAsync("OrderCancelled");
        string confirmations = await host.BindProbeQueueAsync(
            MessagingTopology.OrdersExchange, "order.confirmed");
        await host.GetAsync(confirmations);
        await host.GetAsync(cancels);

        // Assert: not even tried while the first one was stuck, and both
        // published, in sequence, once there was a queue.
        waiting.ProcessedAt.Should().BeNull();
        waiting.Attempts.Should().Be(0);

        async Task<bool> HasFailedTwiceAsync()
        {
            OutboxMessage row = await SingleOutboxRowAsync("OrderConfirmed");
            bool failedTwice = row.Attempts >= 2;
            return failedTwice;
        }
    }

    [Fact]
    public async Task PaymentApproved_confirms_the_order_once()
    {
        // Arrange
        OrderId orderId = await PlaceOrderAsync();
        await using MessagingTestHost host = await CreateHostAsync();
        await host.StartConsumersAsync();
        Guid messageId = Guid.CreateVersion7();
        PaymentApprovedMessage message = new(orderId.ToString());
        string body = MessagingTestHost.ToJson(message);

        // Act: the same message twice, as an at-least-once delivery may do.
        await PublishPaymentApprovedAsync(host, messageId, body);
        await PublishPaymentApprovedAsync(host, messageId, body);
        await MessagingTestHost.WaitUntilAsync(SecondIsIgnored);

        // Assert
        string status = await StatusOfAsync(orderId);
        status.Should().Be(nameof(OrderStatus.Confirmed));
        int confirmations = await CountOutboxRowsAsync("OrderConfirmed");
        confirmations.Should().Be(1);
        int processed = await CountInboxRowsAsync(messageId);
        processed.Should().Be(1);

        bool SecondIsIgnored()
        {
            bool ignored = HasLog(host, LogLevel.Information, "ignored");
            return ignored;
        }
    }

    [Fact]
    public async Task PaymentApproved_for_a_cancelled_order_asks_for_a_refund()
    {
        // Arrange: the customer cancels while the payment is processed.
        OrderId orderId = await PlaceOrderAsync();
        await using MessagingTestHost host = await CreateHostAsync();
        await CancelAsync(host, orderId);
        await host.StartConsumersAsync();
        Guid messageId = Guid.CreateVersion7();
        PaymentApprovedMessage message = new(orderId.ToString());
        string body = MessagingTestHost.ToJson(message);

        // Act
        await PublishPaymentApprovedAsync(host, messageId, body);
        await MessagingTestHost.WaitUntilAsync(RefundIsLogged);

        // Assert: still cancelled, and the message counts as processed.
        string status = await StatusOfAsync(orderId);
        status.Should().Be(nameof(OrderStatus.Cancelled));
        int processed = await CountInboxRowsAsync(messageId);
        processed.Should().Be(1);

        bool RefundIsLogged()
        {
            bool logged = HasLog(
                host, LogLevel.Warning, "the payment must be refunded");
            return logged;
        }
    }

    [Fact]
    public async Task Invalid_message_goes_to_the_dead_letter_queue()
    {
        // Arrange
        await using MessagingTestHost host = await CreateHostAsync();
        await host.StartConsumersAsync();
        Guid messageId = Guid.CreateVersion7();

        // Act
        await PublishPaymentApprovedAsync(host, messageId, "not json");
        string deadLetterQueue = MessagingTopology.DeadLetterQueueOf(
            PaymentApprovedConsumer.QueueName);
        BasicGetResult dead = await host.GetAsync(deadLetterQueue);

        // Assert: the same message, with the reason, and no retries used.
        dead.BasicProperties.MessageId.Should().Be(messageId.ToString());
        IDictionary<string, object?> headers = dead.BasicProperties.Headers!;
        headers.Should().ContainKey(MessageConsumerHost.ErrorHeader);
        headers[MessageConsumerHost.AttemptHeader].Should().Be(0);
    }

    [Fact]
    public async Task Dead_letters_raise_an_alert_only_once()
    {
        // Arrange
        await using MessagingTestHost host = await CreateHostAsync();
        await host.StartConsumersAsync();

        // Act: one message that can never succeed, and time for more than
        // one check of the queue (every 10 seconds).
        await PublishPaymentApprovedAsync(
            host, Guid.CreateVersion7(), "not json");
        await MessagingTestHost.WaitUntilAsync(IsAlerted);
        await Task.Delay(TimeSpan.FromSeconds(12));

        // Assert
        FakeLogRecord alert = Alerts().Should().ContainSingle().Which;
        alert.Message.Should().Contain(
            "1 message(s) in orders.payment-approved.dlq");

        bool IsAlerted()
        {
            bool alerted = Alerts().Count > 0;
            return alerted;
        }

        List<FakeLogRecord> Alerts()
        {
            List<FakeLogRecord> alerts =
            [
                .. host.Logs.GetSnapshot()
                    .Where(log => log.Level == LogLevel.Critical)
            ];
            return alerts;
        }
    }

    [Fact]
    public async Task Order_without_a_payment_answer_is_cancelled()
    {
        // Arrange: two orders past the deadline, and only one was paid.
        OrderId unpaid = await PlaceOrderAsync();
        RequestedItem orderItem = new(ProductId, 3);
        OrderId paid = await _database.PlaceAsync("key-2", orderItem);
        await using MessagingTestHost host = await CreateHostAsync(
            paymentTimeout: TimeSpan.FromMinutes(3));
        await ApproveAsync(host, paid);

        // Act
        await host.StartWorkersAsync();
        await MessagingTestHost.WaitUntilAsync(IsCancelledAsync);

        // Assert: 10 in stock, less the 3 of the paid order.
        string paidStatus = await StatusOfAsync(paid);
        paidStatus.Should().Be(nameof(OrderStatus.Confirmed));
        int stock = await _database.StockOfAsync(ProductId);
        stock.Should().Be(7);
        int cancels = await CountOutboxRowsAsync("OrderCancelled");
        cancels.Should().Be(1);

        async Task<bool> IsCancelledAsync()
        {
            string status = await StatusOfAsync(unpaid);
            bool cancelled = status == nameof(OrderStatus.Cancelled);
            return cancelled;
        }
    }

    [Fact]
    public async Task Transient_failure_is_tried_again_after_a_wait()
    {
        // Arrange: the first attempt meets a concurrency conflict.
        OrderId orderId = await PlaceOrderAsync();
        FailingOnce failingOnce = new();
        await using MessagingTestHost host = await CreateHostAsync(
            services => ReplaceApproveHandler(services, failingOnce));
        await host.StartConsumersAsync();
        Guid messageId = Guid.CreateVersion7();
        PaymentApprovedMessage message = new(orderId.ToString());
        string body = MessagingTestHost.ToJson(message);

        // Act: about 5 seconds, the first wait.
        await PublishPaymentApprovedAsync(host, messageId, body);
        await MessagingTestHost.WaitUntilAsync(IsConfirmedAsync);

        // Assert
        failingOnce.Calls.Should().Be(2);
        bool retryLogged = HasLog(
            host, LogLevel.Warning, "failed (attempt 1 of 4)");
        retryLogged.Should().BeTrue();

        async Task<bool> IsConfirmedAsync()
        {
            string status = await StatusOfAsync(orderId);
            bool confirmed = status == nameof(OrderStatus.Confirmed);
            return confirmed;
        }
    }

    private async Task<MessagingTestHost> CreateHostAsync(
        Action<IServiceCollection>? replace = null,
        TimeSpan? paymentTimeout = null)
    {
        string sqlConnectionString = _database.ConnectionString;
        MessagingTestHost host = await MessagingTestHost.CreateAsync(
            sqlConnectionString,
            _rabbitMqConnectionString,
            replace,
            paymentTimeout);
        return host;
    }

    private async Task<OrderId> PlaceOrderAsync()
    {
        RequestedItem orderItem = new(ProductId, 2);
        OrderId orderId = await _database.PlaceAsync("key-1", orderItem);
        return orderId;
    }

    private static async Task CancelAsync(
        MessagingTestHost host,
        OrderId orderId)
    {
        await using AsyncServiceScope scope =
            host.Services.CreateAsyncScope();
        IRequestHandler<CancelOrderCommand, Result<OrderDto>> handler =
            scope.ServiceProvider.GetRequiredService<
                IRequestHandler<CancelOrderCommand, Result<OrderDto>>>();
        CancelOrderCommand command =
            new(orderId.ToString(), TestDatabase.CustomerId);

        Result<OrderDto> result = await handler.Handle(command, default);
        result.IsError.Should().BeFalse();
    }

    private static async Task ApproveAsync(
        MessagingTestHost host,
        OrderId orderId)
    {
        await using AsyncServiceScope scope =
            host.Services.CreateAsyncScope();
        IRequestHandler<ApproveOrderPaymentCommand, Result<OrderDto>> handler =
            scope.ServiceProvider.GetRequiredService<
                IRequestHandler<ApproveOrderPaymentCommand,
                    Result<OrderDto>>>();
        ApproveOrderPaymentCommand command = new(orderId);

        Result<OrderDto> result = await handler.Handle(command, default);
        result.IsError.Should().BeFalse();
    }

    private static async Task PublishPaymentApprovedAsync(
        MessagingTestHost host,
        Guid messageId,
        string body)
    {
        await host.PublishAsync(
            MessagingTopology.PaymentsExchange,
            "payment.approved",
            messageId,
            body);
    }

    private static bool HasLog(
        MessagingTestHost host,
        LogLevel level,
        string text)
    {
        IReadOnlyList<FakeLogRecord> logs = host.Logs.GetSnapshot();
        bool found = logs.Any(
            log => log.Level == level && log.Message.Contains(text));
        return found;
    }

    private async Task<string> StatusOfAsync(OrderId orderId)
    {
        await using OrderManagementDbContext context =
            _database.CreateContext();
        string status = await context.Orders
            .Where(order => order.Id == orderId.Number)
            .Select(order => order.Status)
            .SingleAsync();
        return status;
    }

    private async Task<OutboxMessage> SingleOutboxRowAsync(string type)
    {
        await using OrderManagementDbContext context =
            _database.CreateContext();
        OutboxMessage row = await context.OutboxMessages
            .SingleAsync(message => message.Type == type);
        return row;
    }

    private async Task AddStuckConfirmationsAsync(int count)
    {
        // Older than any order the test places.
        DateTime start = TestDatabase.Now.UtcDateTime.AddHours(-1);
        List<OutboxMessage> rows = [];
        for (int index = 0; index < count; index++)
        {
            string orderId = $"ORD-{20001 + index}";
            DateTime occurredAt = start.AddSeconds(index);
            OutboxMessage row =
                CreateRow("OrderConfirmed", orderId, occurredAt);
            rows.Add(row);
        }

        await AddOutboxRowsAsync(rows);
    }

    private async Task AddOutboxRowsAsync(List<OutboxMessage> rows)
    {
        await using OrderManagementDbContext context =
            _database.CreateContext();
        context.OutboxMessages.AddRange(rows);
        await context.SaveChangesAsync();
    }

    private static OutboxMessage CreateRow(
        string type,
        string orderId,
        DateTime occurredAt)
    {
        var message = new { orderId };
        string content = MessagingTestHost.ToJson(message);
        OutboxMessage row = new()
        {
            Type = type,
            OrderId = orderId,
            Content = content,
            OccurredAt = occurredAt
        };

        return row;
    }

    private async Task<int> CountPendingRowsAsync(string type)
    {
        await using OrderManagementDbContext context =
            _database.CreateContext();
        int count = await context.OutboxMessages.CountAsync(
            message => message.Type == type && message.ProcessedAt == null);
        return count;
    }

    private async Task<int> CountOutboxRowsAsync(string type)
    {
        await using OrderManagementDbContext context =
            _database.CreateContext();
        int count = await context.OutboxMessages
            .CountAsync(message => message.Type == type);
        return count;
    }

    private async Task<int> CountInboxRowsAsync(Guid messageId)
    {
        await using OrderManagementDbContext context =
            _database.CreateContext();
        int count = await context.ProcessedMessages
            .CountAsync(message => message.MessageId == messageId);
        return count;
    }

    // Registered last, so it wins over the handler AddApplication
    // registered. Wraps the real handler, without its decorators.
    private static void ReplaceApproveHandler(
        IServiceCollection services,
        FailingOnce failingOnce)
    {
        services.AddScoped<
            IRequestHandler<ApproveOrderPaymentCommand, Result<OrderDto>>>(
            Create);

        IRequestHandler<ApproveOrderPaymentCommand, Result<OrderDto>> Create(
            IServiceProvider provider)
        {
            ApproveOrderPaymentCommandHandler real = new(
                provider.GetRequiredService<IOrderRepository>(),
                provider.GetRequiredService<IUnitOfWork>());
            FailingOnceHandler handler = new(failingOnce, real);
            return handler;
        }
    }

    // Counts the calls; shared by every scope of the test.
    private sealed class FailingOnce
    {
        private int _calls;

        public int Calls => _calls;

        public int Next()
        {
            int calls = Interlocked.Increment(ref _calls);
            return calls;
        }
    }

    private sealed class FailingOnceHandler(
        FailingOnce failingOnce,
        ApproveOrderPaymentCommandHandler real)
        : IRequestHandler<ApproveOrderPaymentCommand, Result<OrderDto>>
    {
        public async Task<Result<OrderDto>> Handle(
            ApproveOrderPaymentCommand request,
            CancellationToken cancellationToken)
        {
            int call = failingOnce.Next();
            if (call == 1)
            {
                InvalidOperationException cause = new("Simulated.");
                throw new ConcurrencyConflictException(
                    "Another request changed the order first.", cause);
            }

            Result<OrderDto> result =
                await real.Handle(request, cancellationToken);
            return result;
        }
    }
}
