using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using OrderManagement.Api.Controllers;

namespace OrderManagement.Api.IntegrationTests;

internal static class HttpTestExtensions
{
    /// <summary>The assessment's example request.</summary>
    public static object ExampleOrder(string customerId = ApiFactory.CustomerId)
    {
        object body = new
        {
            customerId,
            items = new[]
            {
                new { productId = "PROD-001", quantity = 2 },
                new { productId = "PROD-002", quantity = 1 }
            }
        };

        return body;
    }

    /// <summary>POST /api/orders with an <c>Idempotency-Key</c>.</summary>
    public static async Task<HttpResponseMessage> PlaceOrderAsync(
        this HttpClient client,
        string? idempotencyKey,
        object body)
    {
        HttpRequestMessage request = new(HttpMethod.Post, "/api/orders")
        {
            Content = JsonContent.Create(body)
        };
        if (idempotencyKey is not null)
        {
            request.Headers.Add(
                OrdersController.IdempotencyKeyHeader, idempotencyKey);
        }

        HttpResponseMessage response = await client.SendAsync(request);
        return response;
    }

    /// <summary>
    ///     The "errorCodes" of a problem response. It also checks the content
    ///     type, so every error test makes sure of it.
    /// </summary>
    public static async Task<List<string>> ErrorCodesAsync(
        this HttpResponseMessage response)
    {
        string? mediaType = response.Content.Headers.ContentType?.MediaType;
        mediaType.Should().Be("application/problem+json");

        string content = await response.Content.ReadAsStringAsync();
        using JsonDocument document = JsonDocument.Parse(content);
        JsonElement codes = document.RootElement.GetProperty("errorCodes");
        List<string> errorCodes =
            [.. codes.EnumerateArray().Select(code => code.GetString()!)];

        return errorCodes;
    }
}
