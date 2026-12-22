using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrderManagement.WarehouseService.Messaging;
using OrderManagement.WarehouseService.Messaging.Consumers;
using OrderManagement.WarehouseService.Outbox;
using OrderManagement.WarehouseService.Persistence;
using OrderManagement.WarehouseService.Shipments;
using OrderManagement.WarehouseService.Simulation;

namespace OrderManagement.WarehouseService;

/// <summary>
///     Registers the warehouse service: its database, the simulation
///     settings and the background workers.
/// </summary>
/// <remarks>
///     Where it is called: in Program.cs, and in the integration tests,
///     which build the same container.
/// </remarks>
internal static class DependencyInjection
{
    public const string ConnectionStringName = "Warehouse";

    public static IServiceCollection AddWarehouseService(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<WarehouseDbContext>(ConfigureDbContext);
        services.TryAddSingleton(TimeProvider.System);

        SimulationSettings settings = ReadSimulationSettings(configuration);
        services.AddSingleton(settings);

        AddMessaging(services);

        return services;

        void ConfigureDbContext(DbContextOptionsBuilder options)
        {
            // Read here, when the first context is created, and not when
            // AddWarehouseService runs, so the tests can set it afterwards.
            string connectionString = GetConnectionString(configuration);
            options.UseSqlServer(connectionString, ConfigureSqlServer);
        }
    }

    /// <summary>
    ///     Applies the pending migrations, creating the database when it
    ///     does not exist.
    /// </summary>
    /// <remarks>
    ///     Where it is used: at startup, in Development only, as in the
    ///     other services.
    /// </remarks>
    public static async Task MigrateDatabaseAsync(
        this IServiceProvider services)
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        WarehouseDbContext context = scope.ServiceProvider
            .GetRequiredService<WarehouseDbContext>();
        await context.Database.MigrateAsync();
    }

    // The outbox relay, the consumers of order.confirmed and
    // order.cancelled, the monitor of their dead-letter queues, and the
    // dispatcher that ships the ready orders.
    private static void AddMessaging(IServiceCollection services)
    {
        services.AddSingleton<RabbitMqConnection>();

        services.AddSingleton<IMessageConsumer, OrderConfirmedConsumer>();
        services.AddSingleton<IMessageConsumer, OrderCancelledConsumer>();

        services.AddHostedService<OutboxMessagePublisherWorker>();
        services.AddHostedService<MessageConsumerHost>();
        services.AddHostedService<DeadLetterMonitor>();
        services.AddHostedService<ShipmentDispatcher>();
    }

    // Without the section, the default preparation time.
    private static SimulationSettings ReadSimulationSettings(
        IConfiguration configuration)
    {
        IConfigurationSection section =
            configuration.GetSection(SimulationSettings.SectionName);
        SimulationSettings settings = section.Get<SimulationSettings>()
            ?? SimulationSettings.Default;

        // Invalid settings stop the startup, instead of simulating
        // something other than what was asked.
        List<string> errors = settings.Validate();
        if (errors.Count > 0)
        {
            string details = string.Join(" ", errors);
            throw new InvalidOperationException(
                $"The section '{SimulationSettings.SectionName}' is "
                    + $"invalid: {details}");
        }

        return settings;
    }

    // The same retries as the other services.
    private static void ConfigureSqlServer(
        SqlServerDbContextOptionsBuilder sqlServer)
    {
        TimeSpan maxRetryDelay = TimeSpan.FromSeconds(5);
        sqlServer.EnableRetryOnFailure(
            maxRetryCount: 3,
            maxRetryDelay: maxRetryDelay,
            errorNumbersToAdd: null);
    }

    private static string GetConnectionString(IConfiguration configuration)
    {
        string? connectionString =
            configuration.GetConnectionString(ConnectionStringName);

        // No default: each environment must give its own.
        if (connectionString is null)
        {
            throw new InvalidOperationException(
                $"The connection string '{ConnectionStringName}' is missing.");
        }

        return connectionString;
    }
}
