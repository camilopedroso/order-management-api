using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrderManagement.PaymentService.Messaging;
using OrderManagement.PaymentService.Messaging.Consumers;
using OrderManagement.PaymentService.Outbox;
using OrderManagement.PaymentService.Persistence;
using OrderManagement.PaymentService.Simulation;

namespace OrderManagement.PaymentService;

/// <summary>
///     Registers the payment service: its database, the simulated provider
///     and the RabbitMQ workers.
/// </summary>
/// <remarks>
///     Where it is called: in Program.cs, and in the integration tests,
///     which build the same container without the web host.
/// </remarks>
internal static class DependencyInjection
{
    public const string ConnectionStringName = "Payments";

    public static IServiceCollection AddPaymentService(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<PaymentDbContext>(ConfigureDbContext);
        services.TryAddSingleton(TimeProvider.System);

        AddSimulation(services, configuration);
        AddMessaging(services);

        return services;

        void ConfigureDbContext(DbContextOptionsBuilder options)
        {
            // Read here, when the first context is created, and not when
            // AddPaymentService runs, so the tests can set it afterwards.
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
    ///     orders service.
    /// </remarks>
    public static async Task MigrateDatabaseAsync(
        this IServiceProvider services)
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        PaymentDbContext context = scope.ServiceProvider
            .GetRequiredService<PaymentDbContext>();
        await context.Database.MigrateAsync();
    }

    // The provider starts with the settings of the appsettings.
    private static void AddSimulation(
        IServiceCollection services,
        IConfiguration configuration)
    {
        SimulationSettings settings = ReadSimulationSettings(configuration);

        // Why the settings are not registered as a service: Minimal API
        // would then bind every SimulationSettings parameter from the
        // container, and the PUT would receive the current settings
        // instead of the request's body.
        services.AddSingleton(CreateSimulator);

        PaymentSimulator CreateSimulator(IServiceProvider provider)
        {
            ILogger<PaymentSimulator> logger = provider
                .GetRequiredService<ILogger<PaymentSimulator>>();
            PaymentSimulator simulator = new(settings, logger);
            return simulator;
        }
    }

    // The outbox relay, the consumer of order.created and the monitor of
    // its dead-letter queue, all running in the background of the service.
    private static void AddMessaging(IServiceCollection services)
    {
        services.AddSingleton<RabbitMqConnection>();

        services.AddSingleton<IMessageConsumer, OrderCreatedConsumer>();

        services.AddHostedService<OutboxMessagePublisherWorker>();
        services.AddHostedService<MessageConsumerHost>();
        services.AddHostedService<DeadLetterMonitor>();
    }

    // Without the section, every payment is approved.
    private static SimulationSettings ReadSimulationSettings(
        IConfiguration configuration)
    {
        IConfigurationSection section =
            configuration.GetSection(SimulationSettings.SectionName);
        SimulationSettings settings = section.Get<SimulationSettings>()
            ?? SimulationSettings.ApproveAll;

        // Invalid settings stop the startup, instead of simulating
        // something other than what was asked.
        Dictionary<string, string[]> errors = settings.Validate();
        if (errors.Count > 0)
        {
            IEnumerable<string> messages =
                errors.SelectMany(error => error.Value);
            string details = string.Join(" ", messages);
            throw new InvalidOperationException(
                $"The section '{SimulationSettings.SectionName}' is "
                    + $"invalid: {details}");
        }

        return settings;
    }

    // The same retries as the orders service: short, so a database that is
    // really down fails the message in seconds and sends it to a retry
    // queue.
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
