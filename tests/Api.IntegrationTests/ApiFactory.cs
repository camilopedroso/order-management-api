using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OrderManagement.Contracts.Auth;
using OrderManagement.Tests.Shared;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>
///     The whole API in memory, as Program.cs builds it, over a database of
///     its own in the SQL Server container.
/// </summary>
/// <remarks>
///     Development environment: the API migrates and seeds the database at
///     startup, and the token endpoint is open, as for someone trying it.
/// </remarks>
/// <param name="sqlServer">The container with the database.</param>
/// <param name="pagingMode">
///     The <c>Paging:Mode</c> setting; null keeps the one of the
///     appsettings.
/// </param>
public sealed class ApiFactory(
    SqlServerFixture sqlServer,
    string? pagingMode = null) : WebApplicationFactory<Program>
{
    public const string CustomerId = "CUST-1001";

    private readonly string _connectionString =
        sqlServer.CreateDatabaseConnectionString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        // Fully named: OrderManagement.Api also has a DependencyInjection.
        string name =
            Infrastructure.DependencyInjection.ConnectionStringName;
        string key = $"ConnectionStrings:{name}";
        builder.UseSetting(key, _connectionString);
        if (pagingMode is not null)
        {
            builder.UseSetting("Paging:Mode", pagingMode);
        }

        builder.ConfigureTestServices(RemoveMessaging);
    }

    // These tests are about HTTP: the outbox relay and the consumers run
    // in the Infrastructure integration tests, against a real RabbitMQ.
    // Without them, no test here waits for a broker that is not there.
    private static void RemoveMessaging(IServiceCollection services)
    {
        List<ServiceDescriptor> messaging =
            [.. services.Where(IsMessagingWorker)];
        foreach (ServiceDescriptor descriptor in messaging)
        {
            services.Remove(descriptor);
        }

        static bool IsMessagingWorker(ServiceDescriptor descriptor)
        {
            string? assembly =
                descriptor.ImplementationType?.Assembly.GetName().Name;
            bool isWorker = descriptor.ServiceType == typeof(IHostedService)
                && assembly == "OrderManagement.Infrastructure";
            return isWorker;
        }
    }

    /// <summary>A client signed in as <paramref name="customerId"/>.</summary>
    public async Task<HttpClient> CreateClientForAsync(
        string customerId = CustomerId)
    {
        HttpClient client = CreateClient();
        await SignInAsync(client, customerId);
        return client;
    }

    /// <summary>
    ///     Gets a token from <c>POST /api/dev/token</c> and puts it in the
    ///     client's <c>Authorization</c> header.
    /// </summary>
    public static async Task SignInAsync(
        HttpClient client,
        string customerId = CustomerId)
    {
        TokenRequest request = new(customerId);
        HttpResponseMessage response =
            await client.PostAsJsonAsync("/api/dev/token", request);
        response.EnsureSuccessStatusCode();

        TokenResponse? token =
            await response.Content.ReadFromJsonAsync<TokenResponse>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token!.AccessToken);
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
