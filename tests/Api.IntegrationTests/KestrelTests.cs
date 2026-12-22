using System.Net;
using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using OrderManagement.Tests.Shared;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>
///     The API on Kestrel, the real web server, listening on a real port.
/// </summary>
/// <remarks>
///     Why: the other tests of this project use the TestServer, which runs
///     in memory. It reads no HTTP from the network and ignores Kestrel's
///     limits, so it can never show the problems tested here. One of them
///     was real: a body that was too large became a 500.
///     How: <c>UseKestrel(0)</c> replaces the TestServer, on any free port.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class KestrelTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const int OneMegabyte = 1024 * 1024;

    private readonly ApiFactory _api = new(sqlServer);
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        // Before the first client, which starts the server.
        _api.UseKestrel(0);
        _client = await _api.CreateClientForAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    [Trait("Category", "Kestrel")]
    public async Task The_Largest_Order_Should_Fit_In_The_Body_Limit()
    {
        // Arrange: 100 items, the most an order can have. They use the 100
        // units of the product.
        var orderItem = new { productId = "PROD-001", quantity = 1 };
        object body = new
        {
            customerId = ApiFactory.CustomerId,
            items = Enumerable.Repeat(orderItem, 100)
        };

        // Act
        HttpResponseMessage response =
            await _client.PlaceOrderAsync("key-1", body);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    [Trait("Category", "Kestrel")]
    public async Task No_Response_Should_Name_The_Server()
    {
        // Act
        HttpResponseMessage response = await _client.GetAsync("/api/orders");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.Contains("Server").Should().BeFalse();
    }

    [Fact]
    [Trait("Category", "Kestrel")]
    public async Task A_Body_Declared_Too_Large_Should_Be_413()
    {
        // Act: only the size is sent. The API refuses it without waiting
        // for the body.
        string response = await SendRawAsync(
            $"Content-Length: {OneMegabyte}", body: string.Empty);

        // Assert
        ShouldBeProblem(response, 413, "Request.TooLarge");
    }

    [Fact]
    [Trait("Category", "Kestrel")]
    public async Task A_Body_That_Grows_Too_Large_Should_Be_413()
    {
        // Arrange: sent in chunks, a body does not declare its total size.
        string text = new('a', 100 * 1024);
        string start = "{\"customerId\":\"";
        int size = start.Length + text.Length;
        string chunk = $"{size:X}\r\n{start}{text}\r\n";

        // Act
        string response =
            await SendRawAsync("Transfer-Encoding: chunked", chunk);

        // Assert
        ShouldBeProblem(response, 413, "Request.TooLarge");
    }

    [Fact]
    [Trait("Category", "Kestrel")]
    public async Task A_Malformed_Http_Body_Should_Be_400()
    {
        // Act: "ZZ" should be the size of the chunk, in hexadecimal.
        string response =
            await SendRawAsync("Transfer-Encoding: chunked", "ZZ\r\nxx\r\n");

        // Assert
        ShouldBeProblem(response, 400, "Request.Invalid");
    }

    private static void ShouldBeProblem(
        string response,
        int statusCode,
        string errorCode)
    {
        response.Should().StartWith($"HTTP/1.1 {statusCode} ")
            .And.Contain("application/problem+json")
            .And.Contain($"\"errorCodes\":[\"{errorCode}\"]")
            .And.Contain("traceId")
            .And.NotContain("Exception");
    }

    // Writes POST /api/orders by hand and returns the whole response, as
    // text. Why not the HttpClient: it only sends well-formed requests.
    private async Task<string> SendRawAsync(string bodyHeader, string body)
    {
        Uri address = _client.BaseAddress!;
        string request = string.Join(
            "\r\n",
            "POST /api/orders HTTP/1.1",
            $"Host: {address.Authority}",
            $"Authorization: {_client.DefaultRequestHeaders.Authorization}",
            "Content-Type: application/json",
            "Idempotency-Key: key-raw",
            bodyHeader,
            string.Empty,
            body);
        byte[] bytes = Encoding.ASCII.GetBytes(request);

        // Never waits forever for an answer that does not come.
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(15));
        using TcpClient tcp = new();
        await tcp.ConnectAsync(address.Host, address.Port, timeout.Token);
        NetworkStream stream = tcp.GetStream();
        await stream.WriteAsync(bytes, timeout.Token);

        // The response comes in chunks, and an empty one marks its end.
        // Why not wait for the server to close the connection: it first
        // waits some seconds for the rest of the refused body.
        const string lastChunk = "\r\n0\r\n\r\n";
        StringBuilder received = new();
        byte[] buffer = new byte[4096];
        string response = string.Empty;
        while (!response.EndsWith(lastChunk, StringComparison.Ordinal))
        {
            int count = await stream.ReadAsync(buffer, timeout.Token);
            if (count == 0)
            {
                break;
            }

            string part = Encoding.UTF8.GetString(buffer, 0, count);
            received.Append(part);
            response = received.ToString();
        }

        return response;
    }
}
