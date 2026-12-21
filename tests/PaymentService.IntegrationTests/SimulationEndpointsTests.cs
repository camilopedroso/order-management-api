using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OrderManagement.Tests.Shared;

namespace OrderManagement.PaymentService.IntegrationTests;

/// <summary>
///     <c>GET</c> and <c>PUT /api/simulation</c>, through the whole HTTP
///     pipeline of Program.cs.
/// </summary>
[Collection(ContainersCollection.Name)]
public sealed class SimulationEndpointsTests(SqlServerFixture sqlServer)
    : IAsyncLifetime
{
    private const string Route = "/api/simulation";

    private PaymentServiceFactory _factory = null!;

    public Task InitializeAsync()
    {
        string connectionString = sqlServer.CreateDatabaseConnectionString();
        _factory = new PaymentServiceFactory(connectionString, "Development");
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Get_returns_the_settings_of_the_appsettings()
    {
        // Arrange
        HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync(Route);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        string body = await response.Content.ReadAsStringAsync();
        body.Should().Be(
            """{"declineAbove":1000.00,"transientFailureRate":0}""");
    }

    [Fact]
    public async Task Put_replaces_the_settings()
    {
        // Arrange
        HttpClient client = _factory.CreateClient();
        var settings = new
        {
            declineAbove = (decimal?)null,
            transientFailureRate = 0.5
        };

        // Act
        HttpResponseMessage put = await client.PutAsJsonAsync(Route, settings);
        HttpResponseMessage get = await client.GetAsync(Route);

        // Assert
        put.StatusCode.Should().Be(HttpStatusCode.OK);
        string body = await get.Content.ReadAsStringAsync();
        body.Should().Be(
            """{"declineAbove":null,"transientFailureRate":0.5}""");
    }

    [Fact]
    public async Task Put_with_invalid_values_returns_400_by_field()
    {
        // Arrange
        HttpClient client = _factory.CreateClient();
        var settings = new { declineAbove = -1, transientFailureRate = 1.5 };

        // Act
        HttpResponseMessage put = await client.PutAsJsonAsync(Route, settings);
        HttpResponseMessage get = await client.GetAsync(Route);

        // Assert: refused, and the settings did not change.
        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using JsonDocument problem = await ReadJsonAsync(put);
        JsonElement errors = problem.RootElement.GetProperty("errors");
        errors.TryGetProperty("declineAbove", out _).Should().BeTrue();
        errors.TryGetProperty("transientFailureRate", out _).Should().BeTrue();

        string body = await get.Content.ReadAsStringAsync();
        body.Should().Contain("\"declineAbove\":1000.00");
    }

    [Fact]
    public async Task Put_with_a_number_as_text_returns_400()
    {
        // Arrange: strict numbers, as in the orders API.
        HttpClient client = _factory.CreateClient();
        string json = """{"declineAbove":"10","transientFailureRate":0}""";
        using StringContent content =
            new(json, Encoding.UTF8, "application/json");

        // Act
        HttpResponseMessage put = await client.PutAsync(Route, content);

        // Assert
        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Outside_Development_the_endpoints_do_not_exist()
    {
        // Arrange
        string connectionString = sqlServer.CreateDatabaseConnectionString();
        await using PaymentServiceFactory production =
            new(connectionString, "Production");
        HttpClient client = production.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync(Route);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<JsonDocument> ReadJsonAsync(
        HttpResponseMessage response)
    {
        Stream stream = await response.Content.ReadAsStreamAsync();
        JsonDocument json = await JsonDocument.ParseAsync(stream);
        return json;
    }
}

/// <summary>
///     The payment service in memory, as Program.cs builds it, without its
///     RabbitMQ workers.
/// </summary>
/// <remarks>
///     Why without the workers: these tests are about HTTP. The consumer
///     and the relay run in <see cref="OrderCreatedConsumerTests"/>,
///     against a real RabbitMQ.
/// </remarks>
internal sealed class PaymentServiceFactory(
    string connectionString,
    string environment) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        string key =
            $"ConnectionStrings:{DependencyInjection.ConnectionStringName}";
        builder.UseSetting(key, connectionString);

        builder.ConfigureTestServices(RemoveWorkers);
    }

    private static void RemoveWorkers(IServiceCollection services)
    {
        List<ServiceDescriptor> workers = [.. services.Where(IsWorker)];
        foreach (ServiceDescriptor descriptor in workers)
        {
            services.Remove(descriptor);
        }

        static bool IsWorker(ServiceDescriptor descriptor)
        {
            string? assembly =
                descriptor.ImplementationType?.Assembly.GetName().Name;
            bool isWorker = descriptor.ServiceType == typeof(IHostedService)
                && assembly == "OrderManagement.PaymentService";
            return isWorker;
        }
    }
}
