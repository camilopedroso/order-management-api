using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Infrastructure.Messaging;
using OrderManagement.Infrastructure.Messaging.Consumers;
using OrderManagement.Infrastructure.Outbox;
using OrderManagement.Infrastructure.PaymentDeadline;
using OrderManagement.Infrastructure.Persistence;
using OrderManagement.Infrastructure.Persistence.Queries;
using OrderManagement.Infrastructure.Persistence.Repositories;

namespace OrderManagement.Infrastructure;

/// <summary>
///     Registers the Infrastructure layer: the SQL Server database behind
///     the Application's persistence interfaces.
/// </summary>
/// <remarks>
///     Where it is called: in the API's <c>Program.cs</c>, after
///     <c>AddApplication</c>.
///     Why the classes are <c>internal</c>: the other layers see only the
///     interfaces registered here (an architecture test checks it).
/// </remarks>
public static class DependencyInjection
{
    public const string ConnectionStringName = "OrderManagement";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // One context per scope (request), shared by the repositories, the
        // unit of work and the queries of that request.
        services.AddDbContext<OrderManagementDbContext>(ConfigureDbContext);

        // Shared by the repositories and the unit of work of a request.
        services.AddScoped<DomainObjectTracker>();

        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IOrderIdGenerator, OrderIdGenerator>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IOrderQueries, OrderQueries>();

        services.TryAddSingleton(TimeProvider.System);

        AddMessaging(services);

        // Read when the worker is created, for the same reason as the
        // connection string below.
        services.AddSingleton(CreatePaymentDeadline);
        services.AddHostedService<PaymentDeadlineWorker>();

        return services;

        PaymentDeadlineSettings CreatePaymentDeadline(IServiceProvider _)
        {
            PaymentDeadlineSettings settings =
                PaymentDeadlineSettings.Read(configuration);
            return settings;
        }

        void ConfigureDbContext(DbContextOptionsBuilder options)
        {
            // Read here, when the first context is created, and not when
            // AddInfrastructure runs, so the tests can set it afterwards.
            string connectionString = GetConnectionString(configuration);
            options.UseSqlServer(connectionString, ConfigureSqlServer);
        }
    }

    // RabbitMQ: the outbox relay, the consumers of the payment and
    // warehouse messages, and the monitor of their dead-letter queues, all
    // running in the background of the API.
    private static void AddMessaging(IServiceCollection services)
    {
        services.AddSingleton<RabbitMqConnection>();

        services.AddSingleton<IMessageConsumer, PaymentApprovedConsumer>();
        services.AddSingleton<IMessageConsumer, PaymentRejectedConsumer>();
        services.AddSingleton<IMessageConsumer, OrderShippedConsumer>();

        services.AddHostedService<OutboxMessagePublisherWorker>();
        services.AddHostedService<MessageConsumerHost>();
        services.AddHostedService<DeadLetterMonitor>();
    }

    /// <summary>
    ///     Applies the pending migrations, creating the database and its
    ///     seed when it does not exist.
    /// </summary>
    /// <remarks>
    ///     Where it is used: at the API's startup, in Development only.
    ///     Why not in production: there, a schema change is a deliberate
    ///     step of the deployment, reviewed before it runs, and not a side
    ///     effect of starting an instance.
    /// </remarks>
    public static async Task MigrateDatabaseAsync(
        this IServiceProvider services)
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        OrderManagementDbContext context = scope.ServiceProvider
            .GetRequiredService<OrderManagementDbContext>();
        await context.Database.MigrateAsync();
    }

    // Retries the transient failures of SQL Server (a dropped connection,
    // a failover). Short: with the database really down, a request should
    // fail in seconds, not in minutes.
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
