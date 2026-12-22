using FluentAssertions;
using FluentValidation.Results;
using Moq;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Paging;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Orders.Queries.GetCustomerOrders;
using OrderManagement.Application.Orders.Queries.GetCustomerOrdersByCursor;
using OrderManagement.Application.Orders.Queries.GetOrderById;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.UnitTests.Orders;

public class QueryHandlerTests
{
    private readonly Mock<IOrderQueries> _orderQueries = new();

    [Fact]
    [Trait("Category", "Query")]
    public async Task GetOrderById_Should_Read_The_Id_Ignoring_Case()
    {
        // Arrange
        OrderDto order = new(
            "ORD-10001",
            TestData.CustomerId,
            "Pending",
            150.00m,
            TestData.Now,
            []);
        _orderQueries
            .Setup(queries => queries.GetByIdAsync(
                OrderId.FromNumber(10001), It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        GetOrderByIdQueryHandler handler = new(_orderQueries.Object);

        // Act
        GetOrderByIdQuery query = new("ord-10001", TestData.CustomerId);
        Result<OrderDto> result = await handler.Handle(query, default);

        // Assert
        result.Value.Should().Be(order);
    }

    [Fact]
    [Trait("Category", "Query")]
    public async Task GetOrderById_Should_Hide_Another_Customers_Order()
    {
        // Arrange: the order exists, but belongs to CUST-1001.
        OrderDto order = new(
            "ORD-10001",
            TestData.CustomerId,
            "Pending",
            150.00m,
            TestData.Now,
            []);
        _orderQueries
            .Setup(queries => queries.GetByIdAsync(
                OrderId.FromNumber(10001), It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        GetOrderByIdQueryHandler handler = new(_orderQueries.Object);
        GetOrderByIdQuery query = new("ORD-10001", "CUST-2002");

        // Act
        Result<OrderDto> result = await handler.Handle(query, default);

        // Assert: the same answer as for an order that does not exist.
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(Errors.Orders.NotFound);
    }

    [Theory]
    [Trait("Category", "Query")]
    [InlineData("not-an-id")]
    [InlineData("ORD-10002")]
    public async Task GetOrderById_Should_Return_Not_Found(string orderId)
    {
        // Arrange
        GetOrderByIdQueryHandler handler = new(_orderQueries.Object);

        // Act
        GetOrderByIdQuery query = new(orderId, TestData.CustomerId);
        Result<OrderDto> result = await handler.Handle(query, default);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(Errors.Orders.NotFound);
    }

    [Fact]
    [Trait("Category", "Query")]
    public async Task GetCustomerOrders_Should_Ask_For_The_Trimmed_Customer()
    {
        // Arrange
        PagedResult<OrderSummaryDto> page = new([], 2, 10, 0);
        _orderQueries
            .Setup(queries => queries.GetCustomerPageAsync(
                TestData.CustomerId, 2, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);
        GetCustomerOrdersQueryHandler handler = new(_orderQueries.Object);
        GetCustomerOrdersQuery query = new(" CUST-1001 ", 2, 10);

        // Act
        Result<PagedResult<OrderSummaryDto>> result =
            await handler.Handle(query, default);

        // Assert
        result.Value.Should().Be(page);
    }

    [Fact]
    [Trait("Category", "Query")]
    public async Task ByCursor_Should_Read_After_The_Decoded_Position()
    {
        // Arrange
        OrderCursor position = new(TestData.Now, 10001);
        CursorPage<OrderSummaryDto> page = new([], 10, null);
        _orderQueries
            .Setup(queries => queries.GetCustomerPageAfterAsync(
                TestData.CustomerId,
                position,
                10,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);
        GetCustomerOrdersByCursorQueryHandler handler =
            new(_orderQueries.Object);
        string cursor = position.Encode();
        GetCustomerOrdersByCursorQuery query =
            new(TestData.CustomerId, cursor, 10);

        // Act
        Result<CursorPage<OrderSummaryDto>> result =
            await handler.Handle(query, default);

        // Assert
        result.Value.Should().Be(page);
    }

    // Not base64, base64 of "abc", of "1.2.3", of "-1.5" and of a time
    // after the year 9999.
    [Theory]
    [Trait("Category", "Query")]
    [InlineData("")]
    [InlineData("not a cursor!")]
    [InlineData("YWJj")]
    [InlineData("MS4yLjM")]
    [InlineData("LTEuNQ")]
    [InlineData("OTIyMzM3MjAzNjg1NDc3NTgwNy4x")]
    public async Task ByCursor_Should_Refuse_A_Cursor_It_Did_Not_Give(
        string cursor)
    {
        // Arrange
        GetCustomerOrdersByCursorQueryHandler handler =
            new(_orderQueries.Object);
        GetCustomerOrdersByCursorQuery query =
            new(TestData.CustomerId, cursor, 10);

        // Act
        Result<CursorPage<OrderSummaryDto>> result =
            await handler.Handle(query, default);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(PagingErrors.InvalidCursor);
    }

    [Theory]
    [Trait("Category", "Validator")]
    [InlineData("", 20, "Order.InvalidCustomerId")]
    [InlineData("CUST-1001", 0, "Paging.InvalidPageSize")]
    [InlineData("CUST-1001", 101, "Paging.InvalidPageSize")]
    public void ByCursor_Validator_Should_Refuse_Bad_Input(
        string customerId,
        int pageSize,
        string expectedCode)
    {
        // Arrange
        GetCustomerOrdersByCursorQueryValidator validator = new();
        GetCustomerOrdersByCursorQuery query =
            new(customerId, Cursor: null, pageSize);

        // Act
        ValidationResult result = validator.Validate(query);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.ErrorCode.Should().Be(expectedCode);
    }

    [Theory]
    [Trait("Category", "Validator")]
    [InlineData("", 1, 20, "Order.InvalidCustomerId")]
    [InlineData("CUST-1001", 0, 20, "Paging.InvalidPage")]
    [InlineData("CUST-1001", 1, 0, "Paging.InvalidPageSize")]
    [InlineData("CUST-1001", 1, 101, "Paging.InvalidPageSize")]
    public void GetCustomerOrders_Validator_Should_Refuse_Bad_Input(
        string customerId,
        int page,
        int pageSize,
        string expectedCode)
    {
        // Arrange
        GetCustomerOrdersQueryValidator validator = new();
        GetCustomerOrdersQuery query = new(customerId, page, pageSize);

        // Act
        ValidationResult result = validator.Validate(query);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.ErrorCode.Should().Be(expectedCode);
    }
}
