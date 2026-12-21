using Testcontainers.RabbitMq;

namespace OrderManagement.Tests.Shared;

/// <summary>A RabbitMQ in a container, shared by the messaging tests.</summary>
/// <remarks>
///     Shared by the orders and payment integration tests, included in each
///     project as a linked file.
/// </remarks>
public sealed class RabbitMqFixture : IAsyncLifetime
{
    // The same image the docker compose will use.
    private readonly RabbitMqContainer _container =
        new RabbitMqBuilder("rabbitmq:4-management").Build();

    public Task InitializeAsync()
    {
        Task started = _container.StartAsync();
        return started;
    }

    public Task DisposeAsync()
    {
        Task disposed = _container.DisposeAsync().AsTask();
        return disposed;
    }

    /// <summary>
    ///     The connection string of a new, empty virtual host.
    /// </summary>
    /// <remarks>
    ///     Why a virtual host per test: it has its own exchanges and queues.
    ///     A message a test leaves behind never reaches the next test.
    /// </remarks>
    public async Task<string> CreateVirtualHostConnectionStringAsync()
    {
        string virtualHost = $"tests_{Guid.NewGuid():N}";
        await RunAsync("rabbitmqctl", "add_vhost", virtualHost);
        await RunAsync(
            "rabbitmqctl",
            "set_permissions",
            "-p",
            virtualHost,
            RabbitMqBuilder.DefaultUsername,
            ".*",
            ".*",
            ".*");

        string server = _container.GetConnectionString().TrimEnd('/');
        string connectionString = $"{server}/{virtualHost}";
        return connectionString;
    }

    private async Task RunAsync(params string[] command)
    {
        DotNet.Testcontainers.Containers.ExecResult result =
            await _container.ExecAsync(command);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"'{string.Join(' ', command)}' failed: {result.Stderr}");
        }
    }
}
