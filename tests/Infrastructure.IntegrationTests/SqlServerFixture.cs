using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace OrderManagement.Infrastructure.IntegrationTests;

/// <summary>
///     One SQL Server container for the whole test assembly; each test gets
///     its own database in it, so the tests never share data. Needs Docker.
/// </summary>
/// <remarks>
///     Why a real SQL Server, and not EF's in-memory provider: what these
///     tests check (the sequence, the unique index, the row version, the
///     check constraints) exists only in a real database.
/// </remarks>
public sealed class SqlServerFixture : IAsyncLifetime
{
    // The same image the docker compose will use.
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
            .Build();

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
    ///     The connection string of a new database; the migrations create it
    ///     on first use.
    /// </summary>
    public string CreateDatabaseConnectionString()
    {
        string server = _container.GetConnectionString();
        SqlConnectionStringBuilder builder = new(server)
        {
            InitialCatalog = $"tests_{Guid.NewGuid():N}"
        };

        return builder.ConnectionString;
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
