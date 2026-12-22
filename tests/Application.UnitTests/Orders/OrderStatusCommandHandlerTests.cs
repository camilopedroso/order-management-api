using FluentAssertions;
using Moq;
using OrderManagement.Application.Common.Exceptions;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Orders.Commands.ApproveOrderPayment;
using OrderManagement.Application.Orders.Commands.CancelOrder;
using OrderManagement.Application.Orders.Commands.ExpireOrderPayment;
using OrderManagement.Application.Orders.Commands.RejectOrderPayment;
using OrderManagement.Application.Orders.Commands.ShipOrder;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Application.UnitTests.Orders;

/// <summary>
///     The commands that move an existing order through its life cycle:
///     cancel (from the API), approve, reject and ship (from the saga's
///     messages) and expire (from the payment deadline).
/// </summary>
public class OrderStatusCommandHandlerTests
{
    private readonly Mock<IOrderRepository> _orderRepository = new();
    private readonly Mock<IProductRepository> _productRepository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Product _product = TestData.Product("PROD-001");
    private readonly Order _order;

    public OrderStatusCommandHandlerTests()
    {
        // 10 in stock, 2 reserved by the order.
        _order = TestData.PendingOrder(_product);

        _orderRepository
            .Setup(repository => repository.GetByIdAsync(
                TestData.OrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_order);
        List<Product> products = [_product];
        _productRepository
            .Setup(repository => repository.GetByIdsAsync(
                It.IsAny<IReadOnlyCollection<string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(products);
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Cancel_Should_Cancel_Give_The_Stock_Back_And_Save()
    {
        // Arrange
        CancelOrderCommandHandler handler = CancelHandler();

        // Act
        CancelOrderCommand command = new("ORD-10001", TestData.CustomerId);
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert
        result.Value.Status.Should().Be("Cancelled");
        _product.StockQuantity.Should().Be(10);
        VerifySaved(Times.Once());
    }

    [Theory]
    [Trait("Category", "Command")]
    [InlineData("10001")]
    [InlineData("ORD-99999")]
    public async Task Cancel_Of_An_Unknown_Id_Should_Return_Not_Found(
        string orderId)
    {
        // Arrange
        CancelOrderCommandHandler handler = CancelHandler();

        // Act
        CancelOrderCommand command = new(orderId, TestData.CustomerId);
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(Errors.Orders.NotFound);
        VerifySaved(Times.Never());
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Cancel_Of_Another_Customers_Order_Should_Be_Not_Found()
    {
        // Arrange
        CancelOrderCommandHandler handler = CancelHandler();
        CancelOrderCommand command = new("ORD-10001", "CUST-2002");

        // Act
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert: the order and its stock are untouched.
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(Errors.Orders.NotFound);
        _order.Status.Should().Be(OrderStatus.Pending);
        _product.StockQuantity.Should().Be(8);
        VerifySaved(Times.Never());
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Cancel_Of_A_Shipped_Order_Should_Be_Refused()
    {
        // Arrange
        _order.Confirm();
        _order.Ship();
        CancelOrderCommandHandler handler = CancelHandler();

        // Act
        CancelOrderCommand command = new("ORD-10001", TestData.CustomerId);
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert
        result.Errors.Should().ContainSingle().Which.Should().Be(
            Errors.Orders.CannotBeCancelled(OrderStatus.Shipped));
        VerifySaved(Times.Never());
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Cancel_Should_Return_Conflict_When_The_Data_Changed()
    {
        // Arrange
        _unitOfWork
            .Setup(unitOfWork => unitOfWork.SaveChangesAsync(
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyConflictException(
                "row changed", new InvalidOperationException()));
        CancelOrderCommandHandler handler = CancelHandler();

        // Act
        CancelOrderCommand command = new("ORD-10001", TestData.CustomerId);
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(ConcurrencyErrors.Conflict);
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Approve_Should_Confirm_And_Save()
    {
        // Arrange
        ApproveOrderPaymentCommandHandler handler =
            new(_orderRepository.Object, _unitOfWork.Object);
        ApproveOrderPaymentCommand command = new(TestData.OrderId);

        // Act
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert
        result.Value.Status.Should().Be("Confirmed");
        VerifySaved(Times.Once());
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Approve_After_A_Cancel_Should_Report_It_Without_Saving()
    {
        // Arrange: the customer cancelled while the payment was processed.
        _order.Cancel([_product]);
        ApproveOrderPaymentCommandHandler handler =
            new(_orderRepository.Object, _unitOfWork.Object);
        ApproveOrderPaymentCommand command = new(TestData.OrderId);

        // Act
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert: the consumer reads this as "refund the payment".
        result.Errors.Should().ContainSingle().Which.Should().Be(
            Errors.Orders.CannotBeConfirmed(OrderStatus.Cancelled));
        VerifySaved(Times.Never());
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Reject_Should_Give_The_Stock_Back_And_Save()
    {
        // Arrange
        RejectOrderPaymentCommandHandler handler = new(
            _orderRepository.Object,
            _productRepository.Object,
            _unitOfWork.Object);
        RejectOrderPaymentCommand command = new(TestData.OrderId);

        // Act
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert
        result.Value.Status.Should().Be("PaymentRejected");
        _product.StockQuantity.Should().Be(10);
        VerifySaved(Times.Once());
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Expire_Should_Cancel_Give_The_Stock_Back_And_Save()
    {
        // Arrange
        ExpireOrderPaymentCommandHandler handler = ExpireHandler();
        ExpireOrderPaymentCommand command = new(TestData.OrderId);

        // Act
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert
        result.Value.Status.Should().Be("Cancelled");
        _product.StockQuantity.Should().Be(10);
        VerifySaved(Times.Once());
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Expire_Of_A_Paid_Order_Should_Change_Nothing()
    {
        // Arrange: the payment was approved at the last moment.
        _order.Confirm();
        ExpireOrderPaymentCommandHandler handler = ExpireHandler();
        ExpireOrderPaymentCommand command = new(TestData.OrderId);

        // Act
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert
        result.Errors.Should().ContainSingle().Which.Should().Be(
            Errors.Orders.CannotExpirePayment(OrderStatus.Confirmed));
        VerifySaved(Times.Never());
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Ship_Should_Ship_A_Confirmed_Order_And_Save()
    {
        // Arrange
        _order.Confirm();
        ShipOrderCommandHandler handler =
            new(_orderRepository.Object, _unitOfWork.Object);
        ShipOrderCommand command = new(TestData.OrderId);

        // Act
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert
        result.Value.Status.Should().Be("Shipped");
        VerifySaved(Times.Once());
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Ship_Of_An_Unknown_Order_Should_Return_Not_Found()
    {
        // Arrange
        ShipOrderCommandHandler handler =
            new(_orderRepository.Object, _unitOfWork.Object);
        ShipOrderCommand command = new(OrderId.FromNumber(99999));

        // Act
        Result<OrderDto> result = await handler.Handle(command, default);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(Errors.Orders.NotFound);
        VerifySaved(Times.Never());
    }

    private ExpireOrderPaymentCommandHandler ExpireHandler()
    {
        ExpireOrderPaymentCommandHandler handler = new(
            _orderRepository.Object,
            _productRepository.Object,
            _unitOfWork.Object);

        return handler;
    }

    private CancelOrderCommandHandler CancelHandler()
    {
        CancelOrderCommandHandler handler = new(
            _orderRepository.Object,
            _productRepository.Object,
            _unitOfWork.Object);

        return handler;
    }

    private void VerifySaved(Times times)
    {
        _unitOfWork.Verify(
            unitOfWork => unitOfWork.SaveChangesAsync(
                It.IsAny<CancellationToken>()),
            times);
    }
}
