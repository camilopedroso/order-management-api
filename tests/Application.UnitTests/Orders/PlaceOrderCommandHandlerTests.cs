using FluentAssertions;
using Moq;
using OrderManagement.Application.Common.Exceptions;
using OrderManagement.Application.Common.Idempotency;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Orders.Commands.PlaceOrder;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.OrderAggregate.Events;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Application.UnitTests.Orders;

public class PlaceOrderCommandHandlerTests
{
    private readonly Mock<IOrderRepository> _orderRepository = new();
    private readonly Mock<IProductRepository> _productRepository = new();
    private readonly Mock<IOrderQueries> _orderQueries = new();
    private readonly Mock<IOrderIdGenerator> _orderIdGenerator = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<TimeProvider> _timeProvider = new();
    private readonly PlaceOrderCommand _command = TestData.PlaceOrderCommand();
    private readonly Product _keyboard = TestData.Product("PROD-001");
    private readonly Product _mouse = TestData.Product("PROD-002");
    private readonly PlaceOrderCommandHandler _handler;

    public PlaceOrderCommandHandlerTests()
    {
        List<Product> products = [_keyboard, _mouse];
        _productRepository
            .Setup(repository => repository.GetByIdsAsync(
                It.IsAny<IReadOnlyCollection<string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(products);
        _orderIdGenerator
            .Setup(generator => generator.NextAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(TestData.OrderId);
        _timeProvider
            .Setup(clock => clock.GetUtcNow())
            .Returns(TestData.Now);

        _handler = new PlaceOrderCommandHandler(
            _orderRepository.Object,
            _productRepository.Object,
            _orderQueries.Object,
            _orderIdGenerator.Object,
            _unitOfWork.Object,
            _timeProvider.Object);
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Place_The_Order_With_Its_Key_And_Event()
    {
        // Act
        Result<PlacedOrder> result = await _handler.Handle(_command, default);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.IsReplay.Should().BeFalse();
        OrderDto order = result.Value.Order;
        order.Id.Should().Be("ORD-10001");
        order.Status.Should().Be("Pending");
        order.TotalAmount.Should().Be(150.00m);
        order.CreatedAt.Should().Be(TestData.Now);

        string expectedHash = RequestFingerprint.Compute(_command);
        IdempotencyKey expectedKey =
            new(TestData.IdempotencyKey, expectedHash);
        _orderRepository.Verify(
            repository => repository.Add(
                It.Is<Order>(placed => placed.GetDomainEvents()
                    .OfType<OrderCreatedDomainEvent>().Any()),
                expectedKey),
            Times.Once);
        _unitOfWork.Verify(
            unitOfWork => unitOfWork.SaveChangesAsync(
                It.IsAny<CancellationToken>()),
            Times.Once);
        _keyboard.StockQuantity.Should().Be(8);
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Return_The_Existing_Order_For_A_Retry()
    {
        // Arrange: the same key, with the same request.
        OrderDto existing = ExistingOrder();
        string sameHash = RequestFingerprint.Compute(_command);
        SetUpPreviousOrder(new IdempotentOrder(existing, sameHash));

        // Act
        Result<PlacedOrder> result = await _handler.Handle(_command, default);

        // Assert: nothing new is created.
        result.Value.IsReplay.Should().BeTrue();
        result.Value.Order.Should().Be(existing);
        VerifyNothingWasSaved();
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Refuse_A_Key_Reused_For_Another_Request()
    {
        // Arrange: the same key, with a different request.
        SetUpPreviousOrder(new IdempotentOrder(ExistingOrder(), "OTHER"));

        // Act
        Result<PlacedOrder> result = await _handler.Handle(_command, default);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(IdempotencyErrors.KeyReused);
        VerifyNothingWasSaved();
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Return_The_Domain_Errors_Without_Saving()
    {
        // Arrange: PROD-001 has 1 unit, the order asks for 2.
        Product scarce = TestData.Product("PROD-001", stock: 1);
        List<Product> products = [scarce, _mouse];
        _productRepository
            .Setup(repository => repository.GetByIdsAsync(
                It.IsAny<IReadOnlyCollection<string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(products);

        // Act
        Result<PlacedOrder> result = await _handler.Handle(_command, default);

        // Assert
        result.Errors.Should().ContainSingle().Which.Should().Be(
            Errors.Products.InsufficientStock("PROD-001"));
        VerifyNothingWasSaved();
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Return_The_Winner_When_A_Twin_Saves_First()
    {
        // Arrange: the lookup finds nothing, a concurrent request with the
        // same key saves first, and the second lookup finds its order.
        OrderDto winner = ExistingOrder();
        string sameHash = RequestFingerprint.Compute(_command);
        _orderQueries
            .SetupSequence(queries => queries.FindByIdempotencyKeyAsync(
                TestData.CustomerId,
                TestData.IdempotencyKey,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((IdempotentOrder?)null)
            .ReturnsAsync(new IdempotentOrder(winner, sameHash));
        _unitOfWork
            .Setup(unitOfWork => unitOfWork.SaveChangesAsync(
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UniqueConstraintViolationException(
                "duplicate key", new InvalidOperationException()));

        // Act
        Result<PlacedOrder> result = await _handler.Handle(_command, default);

        // Assert
        result.Value.IsReplay.Should().BeTrue();
        result.Value.Order.Should().Be(winner);
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Return_Conflict_When_The_Stock_Changed()
    {
        // Arrange
        _unitOfWork
            .Setup(unitOfWork => unitOfWork.SaveChangesAsync(
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyConflictException(
                "row changed", new InvalidOperationException()));

        // Act
        Result<PlacedOrder> result = await _handler.Handle(_command, default);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(ConcurrencyErrors.Conflict);
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Return_The_Twin_When_Its_Stock_Won()
    {
        // Arrange: a concurrent request with the same key updated the
        // stock first, so this one fails on the row version, not on the
        // unique index.
        OrderDto winner = ExistingOrder();
        string sameHash = RequestFingerprint.Compute(_command);
        _orderQueries
            .SetupSequence(queries => queries.FindByIdempotencyKeyAsync(
                TestData.CustomerId,
                TestData.IdempotencyKey,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((IdempotentOrder?)null)
            .ReturnsAsync(new IdempotentOrder(winner, sameHash));
        _unitOfWork
            .Setup(unitOfWork => unitOfWork.SaveChangesAsync(
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyConflictException(
                "row changed", new InvalidOperationException()));

        // Act
        Result<PlacedOrder> result = await _handler.Handle(_command, default);

        // Assert
        result.Value.IsReplay.Should().BeTrue();
        result.Value.Order.Should().Be(winner);
    }

    private static OrderDto ExistingOrder()
    {
        OrderDto existing = new(
            "ORD-10000",
            TestData.CustomerId,
            "Confirmed",
            150.00m,
            TestData.Now,
            []);

        return existing;
    }

    private void SetUpPreviousOrder(IdempotentOrder previous)
    {
        _orderQueries
            .Setup(queries => queries.FindByIdempotencyKeyAsync(
                TestData.CustomerId,
                TestData.IdempotencyKey,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(previous);
    }

    private void VerifyNothingWasSaved()
    {
        _orderRepository.Verify(
            repository => repository.Add(
                It.IsAny<Order>(), It.IsAny<IdempotencyKey>()),
            Times.Never);
        _unitOfWork.Verify(
            unitOfWork => unitOfWork.SaveChangesAsync(
                It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
