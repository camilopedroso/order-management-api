using FluentAssertions;
using FluentValidation.Results;
using Moq;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Paging;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Orders.Queries.GetCustomerOrders;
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
        Result<OrderDto> result =
            await handler.Handle(new GetOrderByIdQuery("ord-10001"), default);

        // Assert
        result.Value.Should().Be(order);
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
        Result<OrderDto> result =
            await handler.Handle(new GetOrderByIdQuery(orderId), default);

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
