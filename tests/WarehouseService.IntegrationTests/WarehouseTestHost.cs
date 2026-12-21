using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Testing;
using OrderManagement.WarehouseService.Messaging;
using OrderManagement.WarehouseService.Persistence;
using RabbitMQ.Client;

namespace OrderManagement.WarehouseService.IntegrationTests;

/// <summary>
///     The service's DI container, as Program.cs builds it, over a migrated
///     database of its own, with the background workers: the outbox relay,
///     the consumers of <c>order.confirmed</c> and <c>order.cancelled</c>,
///     and the dispatcher.
/// </summary>
internal sealed class WarehouseTestHost : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly ServiceProvider _provider;

    private readonly List<IHostedService> _workers;

    private readonly IConnection _probe;

    private readonly string _sqlConnectionString;

    private WarehouseTestHost(
        ServiceProvider provider,
        List<IHostedService> workers,
        IConnection probe,
        string sqlConnectionString)
    {
        _provider = provider;
        _workers = workers;
        _probe = probe;
        _sqlConnectionString = sqlConnectionString;
    }

    public FakeLogCollector Logs => _provider.GetFakeLogCollector();

    /// <summary>
    ///     Builds the container and migrates the database. The workers start
    ///     only with <see cref="StartAsync"/>.
    /// </summary>
    public static async Task<WarehouseTestHost> CreateAsync(
        string sqlConnectionString,
        string rabbitMqConnectionString,
        TimeSpan preparationTime)
    {
        Dictionary<string, string?> settings = new()
        {
            [$"ConnectionStrings:{DependencyInjection.ConnectionStringName}"] =
                sqlConnectionString,
            [$"ConnectionStrings:{RabbitMqConnection.ConnectionStringName}"] =
                rabbitMqConnectionString,
            ["Simulation:PreparationTime"] = preparationTime.ToString()
        };
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        ServiceCollection services = new();
        services.AddSingleton(configuration);
        services.AddFakeLogging();
        services.AddWarehouseService(configuration);

        ServiceProvider provider = services.BuildServiceProvider();
        await provider.MigrateDatabaseAsync();
        List<IHostedService> workers =
            [.. provider.GetServices<IHostedService>()];

        Uri uri = new(rabbitMqConnectionString);
        ConnectionFactory factory = new() { Uri = uri };
        IConnection probe = await factory.CreateConnectionAsync();

        WarehouseTestHost host =
            new(provider, workers, probe, sqlConnectionString);
        return host;
    }

    /// <summary>
    ///     Starts the workers and waits until both consumers listen to
    ///     their queues.
    /// </summary>
    public async Task StartAsync()
    {
        foreach (IHostedService worker in _workers)
        {
            await worker.StartAsync(default);
        }

        await WaitUntilAsync(IsConsuming);

        bool IsConsuming()
        {
            int consuming = Logs.GetSnapshot()
                .Count(log => log.Message.StartsWith("Consuming warehouse."));
            bool both = consuming == 2;
            return both;
        }
    }

    /// <summary>A context of its own, to read what the service saved.</summary>
    public WarehouseDbContext CreateContext()
    {
        DbContextOptions<WarehouseDbContext> options =
            new DbContextOptionsBuilder<WarehouseDbContext>()
                .UseSqlServer(_sqlConnectionString)
                .Options;

        WarehouseDbContext context = new(options);
        return context;
    }

    /// <summary>
    ///     A queue of the test's own, bound to the warehouse exchange, to
    ///     receive what it publishes as the orders service would.
    /// </summary>
    public async Task<string> BindProbeQueueAsync(string routingKey)
    {
        await using IChannel channel = await _probe.CreateChannelAsync();
        string exchange = MessagingTopology.WarehouseExchange;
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
    ///     Publishes an order message as the orders service would, and
    ///     waits for the broker's confirm.
    /// </summary>
    public async Task PublishAsync(
        string routingKey,
        Guid messageId,
        object body)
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
        JsonSerializerOptions json = new(JsonSerializerDefaults.Web);
        string text = JsonSerializer.Serialize(body, json);
        byte[] bytes = Encoding.UTF8.GetBytes(text);

        await channel.BasicPublishAsync(
            MessagingTopology.OrdersExchange,
            routingKey,
            mandatory: true,
            basicProperties: properties,
            body: bytes);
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

        await using (WarehouseDbContext context = CreateContext())
        {
            await context.Database.EnsureDeletedAsync();
        }

        await _probe.DisposeAsync();
        await _provider.DisposeAsync();
    }
}
