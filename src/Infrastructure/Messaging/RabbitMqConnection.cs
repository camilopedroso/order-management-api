using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace OrderManagement.Infrastructure.Messaging;

/// <summary>
///     The single connection of this service to RabbitMQ, opened on first
///     use and shared by the outbox publisher and the consumers.
/// </summary>
/// <remarks>
///     Why one: a connection is a TCP socket, costly to open; the channels
///     created on it are cheap, and each user gets its own.
///     What happens if RabbitMQ is not up yet (in docker compose, the API
///     may start first): it tries again every few seconds, and the API
///     answers its requests meanwhile. The orders wait in the outbox.
///     What happens if the connection drops later: the client library
///     reconnects on its own and declares the queues and consumers again
///     (automatic recovery, on by default).
/// </remarks>
internal sealed class RabbitMqConnection(
    IConfiguration configuration,
    ILogger<RabbitMqConnection> logger) : IAsyncDisposable
{
    public const string ConnectionStringName = "RabbitMq";

    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    // Only one caller opens the connection; the others wait for it.
    private readonly SemaphoreSlim _gate = new(1, 1);

    private IConnection? _connection;

    public async Task<IConnection> GetAsync(
        CancellationToken cancellationToken)
    {
        if (_connection is not null)
        {
            return _connection;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            while (_connection is null)
            {
                _connection = await TryConnectAsync(cancellationToken);
            }

            return _connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _gate.Dispose();
    }

    private async Task<IConnection?> TryConnectAsync(
        CancellationToken cancellationToken)
    {
        string connectionString = GetConnectionString();
        Uri uri = new(connectionString);
        ConnectionFactory factory = new()
        {
            Uri = uri,
            // The name shown in the management UI's Connections tab.
            ClientProvidedName = "order-management"
        };

        try
        {
            IConnection connection =
                await factory.CreateConnectionAsync(cancellationToken);
            logger.LogInformation(
                "Connected to RabbitMQ at {Host}", uri.Host);
            return connection;
        }
        catch (BrokerUnreachableException exception)
        {
            // A Warning, without the stack trace: expected while the broker
            // starts, and repeated every few seconds.
            string reason =
                exception.InnerException?.Message ?? exception.Message;
            logger.LogWarning(
                "RabbitMQ at {Host} is unreachable ({Reason}); trying again "
                    + "in {Delay}",
                uri.Host,
                reason,
                ReconnectDelay);
            await Task.Delay(ReconnectDelay, cancellationToken);
            return null;
        }
    }

    private string GetConnectionString()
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
