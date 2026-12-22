using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Testing;
using OrderManagement.Application;
using OrderManagement.Infrastructure.Messaging;
using OrderManagement.Infrastructure.PaymentDeadline;
using RabbitMQ.Client;

namespace OrderManagement.Infrastructure.IntegrationTests.Messaging;

/// <summary>
///     The service's DI container, as the API builds it, with only the
///     background workers running: the outbox relay and the consumers.
/// </summary>
internal sealed class MessagingTestHost : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    // The orders of the tests have a fixed date, in the past. Without a
    // long deadline, every one of them would be late, and cancelled.
    private static readonly TimeSpan NoDeadline = TimeSpan.FromDays(36500);

    private readonly ServiceProvider _provider;

    private readonly List<IHostedService> _workers;

    private readonly IConnection _probe;

    private MessagingTestHost(
        ServiceProvider provider,
        List<IHostedService> workers,
        IConnection probe)
    {
        _provider = provider;
        _workers = workers;
        _probe = probe;
    }

    public IServiceProvider Services => _provider;

    public FakeLogCollector Logs => _provider.GetFakeLogCollector();

    /// <summary>
    ///     Builds the container. <paramref name="replace"/> runs last, so a
    ///     test can replace a service. The workers start only with
    ///     <see cref="StartWorkersAsync"/>. No order expires, unless the
    ///     test gives a <paramref name="paymentTimeout"/>.
    /// </summary>
    public static async Task<MessagingTestHost> CreateAsync(
        string sqlConnectionString,
        string rabbitMqConnectionString,
        Action<IServiceCollection>? replace = null,
        TimeSpan? paymentTimeout = null)
    {
        TimeSpan timeout = paymentTimeout ?? NoDeadline;
        Dictionary<string, string?> settings = new()
        {
            [$"ConnectionStrings:{DependencyInjection.ConnectionStringName}"] =
                sqlConnectionString,
            [$"ConnectionStrings:{RabbitMqConnection.ConnectionStringName}"] =
                rabbitMqConnectionString,
            [PaymentDeadlineSettings.TimeoutKey] = timeout.ToString()
        };
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        ServiceCollection services = new();
        services.AddSingleton(configuration);
        services.AddFakeLogging();
        services.AddApplication();
        services.AddInfrastructure(configuration);
        replace?.Invoke(services);

        ServiceProvider provider = services.BuildServiceProvider();
        List<IHostedService> workers =
            [.. provider.GetServices<IHostedService>()];

        Uri uri = new(rabbitMqConnectionString);
        ConnectionFactory factory = new() { Uri = uri };
        IConnection probe = await factory.CreateConnectionAsync();

        MessagingTestHost host = new(provider, workers, probe);
        return host;
    }

    public async Task StartWorkersAsync()
    {
        foreach (IHostedService worker in _workers)
        {
            await worker.StartAsync(default);
        }
    }

    /// <summary>Waits until the consumers listen to their queues.</summary>
    public async Task StartConsumersAsync()
    {
        await StartWorkersAsync();
        await WaitUntilAsync(AllConsuming);

        bool AllConsuming()
        {
            int consuming = Logs.GetSnapshot()
                .Count(log => log.Message.StartsWith("Consuming orders."));
            return consuming == 3;
        }
    }

    /// <summary>
    ///     A queue of the test's own, bound to an exchange, to see what the
    ///     service publishes.
    /// </summary>
    public async Task<string> BindProbeQueueAsync(
        string exchange,
        string routingKey)
    {
        await using IChannel channel = await _probe.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(
            exchange, ExchangeType.Topic, durable: true);
        // Durable: RabbitMQ 4 no longer accepts a transient queue that
        // outlives its channel. The virtual host is thrown away anyway.
        string queue = $"probe.{routingKey}";
        await channel.QueueDeclareAsync(
            queue, durable: true, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync(queue, exchange, routingKey);

        return queue;
    }

    /// <summary>
    ///     Publishes as the payment or warehouse service would, and waits
    ///     for the broker's confirm.
    /// </summary>
    public async Task PublishAsync(
        string exchange,
        string routingKey,
        Guid messageId,
        string body)
    {
        CreateChannelOptions options = new(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);
        await using IChannel channel =
            await _probe.CreateChannelAsync(options);

        BasicProperties properties = new()
        {
            MessageId = messageId.ToString(),
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent
        };
        byte[] bytes = Encoding.UTF8.GetBytes(body);

        await channel.BasicPublishAsync(
            exchange,
            routingKey,
            mandatory: true,
            basicProperties: properties,
            body: bytes);
    }

    public static string ToJson(object message)
    {
        JsonSerializerOptions options = new(JsonSerializerDefaults.Web);
        string json = JsonSerializer.Serialize(message, options);
        return json;
    }

    /// <summary>Waits for the next message of a queue.</summary>
    public async Task<BasicGetResult> GetAsync(string queue)
    {
        await using IChannel channel = await _probe.CreateChannelAsync();
        BasicGetResult? message = null;

        await WaitUntilAsync(TryGetAsync);
        return message!;

        async Task<bool> TryGetAsync()
        {
            message = await channel.BasicGetAsync(queue, autoAck: true);
            bool received = message is not null;
            return received;
        }
    }

    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        await WaitUntilAsync(Check);

        Task<bool> Check()
        {
            bool met = condition();
            Task<bool> result = Task.FromResult(met);
            return result;
        }
    }

    // Polls, because the workers run on their own: there is no event to
    // wait for.
    public static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        DateTime deadline = DateTime.UtcNow + Timeout;
        while (DateTime.UtcNow < deadline)
        {
            bool met = await condition();
            if (met)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100));
        }

        throw new TimeoutException(
            $"The condition was not met within {Timeout}.");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (IHostedService worker in _workers)
        {
            await worker.StopAsync(default);
        }

        await _probe.DisposeAsync();
        await _provider.DisposeAsync();
    }
}
