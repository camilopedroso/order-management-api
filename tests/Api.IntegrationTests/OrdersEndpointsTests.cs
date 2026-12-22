using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrderManagement.Application.Common.Exceptions;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Application.Orders.Commands.PlaceOrder;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Orders;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Tests.Shared;
using static OrderManagement.Api.IntegrationTests.HttpTestExtensions;

namespace OrderManagement.Api.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public class OrdersEndpointsTests(SqlServerFixture sqlServer)
    : IAsyncLifetime
{
    private readonly ApiFactory _api = new(sqlServer);

    public Task InitializeAsync()
    {
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _api.DisposeAsync();
    }

    [Fact]
    [Trait("Category", "Api")]
    public async Task The_Example_Request_Should_Return_The_Example_Response()
    {
        // Arrange
        HttpClient client = await _api.CreateClientForAsync();

        // Act
        HttpResponseMessage response =
            await client.PlaceOrderAsync("key-1", ExampleOrder());

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location!.ToString()
            .Should().EndWith("/api/orders/ORD-10001");
        string json = await response.Content.ReadAsStringAsync();
        json.Should().Contain("\"id\":\"ORD-10001\"")
            .And.Contain("\"status\":\"Pending\"")
            .And.Contain("\"totalAmount\":150.00")
            .And.Contain("\"unitPrice\":50.00")
            .And.Contain("\"subtotal\":100.00");
        using JsonDocument document = JsonDocument.Parse(json);
        string createdAt = document.RootElement
            .GetProperty("createdAt").GetString()!;
        createdAt.Should().EndWith("Z");
    }

    [Fact]
    [Trait("Category", "Idempotency")]
    public async Task A_Retry_Should_Return_The_Same_Order_Without_A_New_One()
    {
        // Arrange
        HttpClient client = await _api.CreateClientForAsync();
        object body = ExampleOrder();
        HttpResponseMessage first = await client.PlaceOrderAsync("key-1", body);
        OrderResponse? created =
            await first.Content.ReadFromJsonAsync<OrderResponse>();

        // Act
        HttpResponseMessage retry = await client.PlaceOrderAsync("key-1", body);

        // Assert
        retry.StatusCode.Should().Be(HttpStatusCode.OK);
        OrderResponse? replayed =
            await retry.Content.ReadFromJsonAsync<OrderResponse>();
        replayed.Should().BeEquivalentTo(created);
        PagedResponse<OrderSummaryResponse>? page = await client
            .GetFromJsonAsync<PagedResponse<OrderSummaryResponse>>(
                "/api/orders");
        page!.TotalCount.Should().Be(1);
    }

    [Fact]
    [Trait("Category", "Idempotency")]
    public async Task A_Key_Reused_For_Another_Order_Should_Be_422()
    {
        // Arrange
        HttpClient client = await _api.CreateClientForAsync();
        await client.PlaceOrderAsync("key-1", ExampleOrder());
        object other = new
        {
            customerId = ApiFactory.CustomerId,
            items = new[] { new { productId = "PROD-003", quantity = 1 } }
        };

        // Act
        HttpResponseMessage response =
            await client.PlaceOrderAsync("key-1", other);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        List<string> codes = await response.ErrorCodesAsync();
        codes.Should().Equal("Idempotency.KeyReused");
    }

    [Fact]
    [Trait("Category", "Idempotency")]
    public async Task An_Order_Without_A_Key_Should_Be_400_On_The_Header()
    {
        // Arrange
        HttpClient client = await _api.CreateClientForAsync();

        // Act
        HttpResponseMessage response =
            await client.PlaceOrderAsync(null, ExampleOrder());

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        string json = await response.Content.ReadAsStringAsync();
        json.Should().Contain("\"Idempotency-Key\"");
        List<string> codes = await response.ErrorCodesAsync();
        codes.Should().Equal("Idempotency.InvalidKey");
    }

    [Fact]
    [Trait("Category", "Api")]
    public async Task Not_Enough_Stock_Should_Be_409_Without_Retry_After()
    {
        // Arrange: the seed has 100 units of each product.
        HttpClient client = await _api.CreateClientForAsync();
        object body = new
        {
            customerId = ApiFactory.CustomerId,
            items = new[] { new { productId = "PROD-001", quantity = 101 } }
        };

        // Act
        HttpResponseMessage response =
            await client.PlaceOrderAsync("key-1", body);

        // Assert: no retry helps, so no Retry-After.
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        List<string> codes = await response.ErrorCodesAsync();
        codes.Should().Equal("Product.InsufficientStock");
        response.Headers.RetryAfter.Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Api")]
    public async Task A_Concurrency_Conflict_Should_Be_409_With_Retry_After()
    {
        // Arrange: the handler answers as when another request changed the
        // same stock first, which is hard to time over HTTP.
        Mock<IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>>> handler
            = new();
        handler
            .Setup(mock => mock.Handle(
                It.IsAny<PlaceOrderCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ConcurrencyErrors.Conflict);
        using HttpClient client = await CreateClientWithAsync(handler.Object);

        // Act
        HttpResponseMessage response =
            await client.PlaceOrderAsync("key-1", ExampleOrder());

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        List<string> codes = await response.ErrorCodesAsync();
        codes.Should().Equal("Concurrency.Conflict");
        response.Headers.RetryAfter!.Delta.Should().Be(TimeSpan.FromSeconds(1));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task A_Request_Without_A_Token_Should_Be_401()
    {
        // Arrange
        HttpClient client = _api.CreateClient();

        // Act
        HttpResponseMessage response =
            await client.PlaceOrderAsync("key-1", ExampleOrder());

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        List<string> codes = await response.ErrorCodesAsync();
        codes.Should().Equal("Request.Unauthorized");
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task An_Order_For_Another_Customer_Should_Be_403()
    {
        // Arrange
        HttpClient client = await _api.CreateClientForAsync();
        object body = ExampleOrder("CUST-2002");

        // Act
        HttpResponseMessage response =
            await client.PlaceOrderAsync("key-1", body);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        List<string> codes = await response.ErrorCodesAsync();
        codes.Should().Equal("Auth.CustomerMismatch");
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Another_Customers_Order_Should_Be_404()
    {
        // Arrange: CUST-1001 places ORD-10001.
        HttpClient owner = await _api.CreateClientForAsync();
        await owner.PlaceOrderAsync("key-1", ExampleOrder());
        HttpClient stranger = await _api.CreateClientForAsync("CUST-2002");

        // Act
        HttpResponseMessage read =
            await stranger.GetAsync("/api/orders/ORD-10001");
        HttpResponseMessage cancel =
            await stranger.PostAsync("/api/orders/ORD-10001/cancel", null);

        // Assert: the same answer as for an order that does not exist.
        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await read.ErrorCodesAsync()).Should().Equal("Order.NotFound");
        cancel.StatusCode.Should().Be(HttpStatusCode.NotFound);
        HttpResponseMessage ownRead =
            await owner.GetAsync("/api/orders/ORD-10001");
        OrderResponse? order =
            await ownRead.Content.ReadFromJsonAsync<OrderResponse>();
        order!.Status.Should().Be("Pending");
    }

    [Fact]
    [Trait("Category", "Api")]
    public async Task The_List_Should_Page_The_Customers_Orders()
    {
        // Arrange: three orders.
        HttpClient client = await _api.CreateClientForAsync();
        object body = ExampleOrder();
        await client.PlaceOrderAsync("key-1", body);
        await client.PlaceOrderAsync("key-2", body);
        await client.PlaceOrderAsync("key-3", body);

        // Act
        PagedResponse<OrderSummaryResponse>? page = await client
            .GetFromJsonAsync<PagedResponse<OrderSummaryResponse>>(
                "/api/orders?customerId=CUST-1001&page=2&pageSize=2");

        // Assert: newest first, so page 2 has the oldest.
        page!.TotalCount.Should().Be(3);
        page.TotalPages.Should().Be(2);
        page.Items.Should().ContainSingle()
            .Which.Id.Should().Be("ORD-10001");
    }

    [Theory]
    [Trait("Category", "Api")]
    [InlineData(
        "/api/orders?customerId=CUST-2002", 403, "Auth.CustomerMismatch")]
    [InlineData("/api/orders?pageSize=101", 400, "Paging.InvalidPageSize")]
    [InlineData("/api/orders?cursor=abc", 400, "Paging.CursorNotSupported")]
    public async Task A_Bad_List_Request_Should_Be_Refused(
        string url,
        int expectedStatus,
        string expectedCode)
    {
        // Arrange
        HttpClient client = await _api.CreateClientForAsync();

        // Act
        HttpResponseMessage response = await client.GetAsync(url);

        // Assert
        ((int)response.StatusCode).Should().Be(expectedStatus);
        List<string> codes = await response.ErrorCodesAsync();
        codes.Should().Equal(expectedCode);
    }

    [Fact]
    [Trait("Category", "Api")]
    public async Task The_Cursor_Mode_Should_Page_By_Cursor()
    {
        // Arrange: three orders, in an API with Paging:Mode=Cursor.
        await using ApiFactory api = new(sqlServer, pagingMode: "Cursor");
        HttpClient client = await api.CreateClientForAsync();
        object body = ExampleOrder();
        await client.PlaceOrderAsync("key-1", body);
        await client.PlaceOrderAsync("key-2", body);
        await client.PlaceOrderAsync("key-3", body);

        // Act: the first page is the assessment's URL.
        CursorPagedResponse<OrderSummaryResponse>? first = await client
            .GetFromJsonAsync<CursorPagedResponse<OrderSummaryResponse>>(
                "/api/orders?customerId=CUST-1001&page=1&pageSize=2");
        CursorPagedResponse<OrderSummaryResponse>? last = await client
            .GetFromJsonAsync<CursorPagedResponse<OrderSummaryResponse>>(
                $"/api/orders?pageSize=2&cursor={first!.NextCursor}");
        HttpResponseMessage byNumber =
            await client.GetAsync("/api/orders?page=2&pageSize=2");

        // Assert
        first.Items.Should().HaveCount(2);
        last!.Items.Should().ContainSingle()
            .Which.Id.Should().Be("ORD-10001");
        last.NextCursor.Should().BeNull();
        byNumber.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        List<string> codes = await byNumber.ErrorCodesAsync();
        codes.Should().Equal("Paging.PageNotSupported");
    }

    [Fact]
    [Trait("Category", "Api")]
    public async Task A_Cancel_Should_Work_Once_And_Then_Be_409()
    {
        // Arrange
        HttpClient client = await _api.CreateClientForAsync();
        await client.PlaceOrderAsync("key-1", ExampleOrder());

        // Act
        HttpResponseMessage first =
            await client.PostAsync("/api/orders/ORD-10001/cancel", null);
        HttpResponseMessage second =
            await client.PostAsync("/api/orders/ORD-10001/cancel", null);

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        OrderResponse? cancelled =
            await first.Content.ReadFromJsonAsync<OrderResponse>();
        cancelled!.Status.Should().Be("Cancelled");
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        List<string> codes = await second.ErrorCodesAsync();
        codes.Should().Equal("Order.CannotBeCancelled");
    }

    [Fact]
    [Trait("Category", "Api")]
    public async Task Malformed_Json_Should_Be_400_Without_Internal_Details()
    {
        // Arrange
        HttpClient client = await _api.CreateClientForAsync();
        HttpRequestMessage request = new(HttpMethod.Post, "/api/orders")
        {
            Content = new StringContent(
                "{ \"items\": [ { \"quantity\": \"two\" } ] }",
                System.Text.Encoding.UTF8,
                "application/json")
        };
        request.Headers.Add("Idempotency-Key", "key-1");

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        List<string> codes = await response.ErrorCodesAsync();
        codes.Should().Equal("Request.Invalid");
        string json = await response.Content.ReadAsStringAsync();
        json.Should().NotContain("System.");
    }

    [Fact]
    [Trait("Category", "Api")]
    public async Task An_Unexpected_Error_Should_Be_500_Without_Details()
    {
        // Arrange: an exception nobody expected, whose message has what a
        // client must never see. It runs in Development, where ASP.NET Core
        // could show the exception to the client by default.
        InvalidOperationException exception =
            new("Login failed for user 'sa' on server sql-internal.");
        Mock<IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>>> handler
            = new();
        handler
            .Setup(mock => mock.Handle(
                It.IsAny<PlaceOrderCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception);
        using HttpClient client = await CreateClientWithAsync(handler.Object);

        // Act
        HttpResponseMessage response =
            await client.PlaceOrderAsync("key-1", ExampleOrder());

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        List<string> codes = await response.ErrorCodesAsync();
        codes.Should().Equal("Request.Unexpected");
        string json = await response.Content.ReadAsStringAsync();
        json.Should().Contain("traceId")
            .And.NotContain("Login failed")
            .And.NotContain("sql-internal")
            .And.NotContain("InvalidOperationException")
            .And.NotContain("   at ");
    }

    [Fact]
    [Trait("Category", "Api")]
    public async Task An_Unknown_Route_Should_Be_404_With_A_Code()
    {
        // Arrange
        HttpClient client = await _api.CreateClientForAsync();

        // Act
        HttpResponseMessage response = await client.GetAsync("/api/nothing");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        List<string> codes = await response.ErrorCodesAsync();
        codes.Should().Equal("Request.NotFound");
    }

    [Fact]
    [Trait("Category", "Api")]
    public async Task The_OpenApi_Document_Should_List_The_Endpoints()
    {
        // Arrange
        HttpClient client = _api.CreateClient();

        // Act
        string document = await client.GetStringAsync("/openapi/v1.json");

        // Assert
        document.Should().Contain("/api/orders")
            .And.Contain("/api/orders/{id}/cancel")
            .And.Contain("Bearer")
            .And.Contain("Unique per order");
    }

    // A signed-in client of an API whose PlaceOrder handler is replaced.
    // Registered last, it wins over the one AddApplication registered.
    private async Task<HttpClient> CreateClientWithAsync(
        IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>> handler)
    {
        WebApplicationFactory<Program> replaced =
            _api.WithWebHostBuilder(ReplaceHandler);
        HttpClient client = replaced.CreateClient();
        await ApiFactory.SignInAsync(client);
        return client;

        void ReplaceHandler(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(
                services => services.AddScoped(_ => handler));
        }
    }
}
