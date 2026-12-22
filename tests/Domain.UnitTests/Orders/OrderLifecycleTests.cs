using FluentAssertions;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Models;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.OrderAggregate.Events;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Domain.UnitTests.Orders;

public class OrderLifecycleTests
{
    [Fact]
    [Trait("Category", "Domain")]
    public void Confirm_Should_Move_A_Pending_Order_To_Confirmed()
    {
        // Arrange
        Order order = TestData.PendingOrder(TestData.Product());

        // Act
        Result<Order> result = order.Confirm();

        // Assert
        result.IsError.Should().BeFalse();
        order.Status.Should().Be(OrderStatus.Confirmed);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Confirm_Should_Raise_OrderConfirmedDomainEvent()
    {
        // Arrange
        Order order = TestData.PendingOrder(TestData.Product());
        order.ClearDomainEvents();

        // Act
        order.Confirm();

        // Assert
        IReadOnlyList<IDomainEvent> events = order.GetDomainEvents();
        OrderConfirmedDomainEvent expected = new(order.Id.Number);
        events.Should().ContainSingle().Which.Should().Be(expected);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void RejectPayment_Should_Give_The_Stock_Back()
    {
        // Arrange: 10 in stock, 2 reserved by the order.
        Product product = TestData.Product(stock: 10);
        Order order = TestData.PendingOrder(product);

        // Act
        Result<Order> result = order.RejectPayment([product]);

        // Assert
        result.IsError.Should().BeFalse();
        order.Status.Should().Be(OrderStatus.PaymentRejected);
        product.StockQuantity.Should().Be(10);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void RejectPayment_Should_Refuse_An_Order_That_Was_Cancelled()
    {
        // Arrange: cancelled while the payment was being processed.
        Product product = TestData.Product(stock: 10);
        Order order = TestData.PendingOrder(product);
        order.Cancel([product]);

        // Act
        Result<Order> result = order.RejectPayment([product]);

        // Assert: the stock went back once, with the cancel.
        Error expected =
            Errors.Orders.CannotRejectPayment(OrderStatus.Cancelled);
        result.Errors.Should().ContainSingle().Which.Should().Be(expected);
        product.StockQuantity.Should().Be(10);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void ExpirePayment_Should_Cancel_And_Give_The_Stock_Back()
    {
        // Arrange: 10 in stock, 2 reserved by the order.
        Product product = TestData.Product(stock: 10);
        Order order = TestData.PendingOrder(product);
        order.ClearDomainEvents();

        // Act
        Result<Order> result = order.ExpirePayment([product]);

        // Assert
        result.IsError.Should().BeFalse();
        order.Status.Should().Be(OrderStatus.Cancelled);
        product.StockQuantity.Should().Be(10);
        order.GetDomainEvents().Should().ContainSingle()
            .Which.Should().BeOfType<OrderCancelledDomainEvent>();
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void ExpirePayment_Should_Refuse_An_Order_Already_Paid()
    {
        // Arrange: the payment was approved at the last moment.
        Product product = TestData.Product(stock: 10);
        Order order = TestData.PendingOrder(product);
        order.Confirm();

        // Act
        Result<Order> result = order.ExpirePayment([product]);

        // Assert: still paid, and its stock still reserved.
        Error expected =
            Errors.Orders.CannotExpirePayment(OrderStatus.Confirmed);
        result.Errors.Should().ContainSingle().Which.Should().Be(expected);
        order.Status.Should().Be(OrderStatus.Confirmed);
        product.StockQuantity.Should().Be(8);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Cancel_Should_Refuse_An_Order_Whose_Payment_Was_Rejected()
    {
        // Arrange
        Product product = TestData.Product(stock: 10);
        Order order = TestData.PendingOrder(product);
        order.RejectPayment([product]);

        // Act
        Result<Order> result = order.Cancel([product]);

        // Assert
        Error expected =
            Errors.Orders.CannotBeCancelled(OrderStatus.PaymentRejected);
        result.Errors.Should().ContainSingle().Which.Should().Be(expected);
        product.StockQuantity.Should().Be(10);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Confirm_Should_Refuse_An_Order_That_Was_Cancelled()
    {
        // Arrange: cancelled while the payment was being processed.
        Product product = TestData.Product();
        Order order = TestData.PendingOrder(product);
        order.Cancel([product]);

        // Act
        Result<Order> result = order.Confirm();

        // Assert
        Error expected =
            Errors.Orders.CannotBeConfirmed(OrderStatus.Cancelled);
        result.Errors.Should().ContainSingle().Which.Should().Be(expected);
        order.Status.Should().Be(OrderStatus.Cancelled);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Ship_Should_Move_A_Confirmed_Order_To_Shipped()
    {
        // Arrange
        Order order = TestData.PendingOrder(TestData.Product());
        order.Confirm();

        // Act
        Result<Order> result = order.Ship();

        // Assert
        result.IsError.Should().BeFalse();
        order.Status.Should().Be(OrderStatus.Shipped);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Ship_Should_Refuse_A_Pending_Order()
    {
        // Arrange
        Order order = TestData.PendingOrder(TestData.Product());

        // Act
        Result<Order> result = order.Ship();

        // Assert
        Error expected = Errors.Orders.CannotBeShipped(OrderStatus.Pending);
        result.Errors.Should().ContainSingle().Which.Should().Be(expected);
        order.Status.Should().Be(OrderStatus.Pending);
    }

    [Theory]
    [Trait("Category", "Domain")]
    [InlineData(false)]
    [InlineData(true)]
    public void Cancel_Should_Cancel_And_Give_The_Stock_Back(bool confirmed)
    {
        // Arrange: 10 in stock, 2 reserved by the order.
        Product product = TestData.Product(stock: 10);
        Order order = TestData.PendingOrder(product);

        if (confirmed)
        {
            order.Confirm();
        }

        // Act
        Result<Order> result = order.Cancel([product]);

        // Assert
        result.IsError.Should().BeFalse();
        order.Status.Should().Be(OrderStatus.Cancelled);
        product.StockQuantity.Should().Be(10);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Cancel_Should_Raise_OrderCancelledDomainEvent()
    {
        // Arrange
        Product product = TestData.Product();
        Order order = TestData.PendingOrder(product);
        order.ClearDomainEvents();

        // Act
        order.Cancel([product]);

        // Assert
        IReadOnlyList<IDomainEvent> events = order.GetDomainEvents();
        OrderCancelledDomainEvent expected = new(order.Id.Number);
        events.Should().ContainSingle().Which.Should().Be(expected);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Cancel_Should_Refuse_A_Shipped_Order()
    {
        // Arrange
        Product product = TestData.Product(stock: 10);
        Order order = TestData.PendingOrder(product);
        order.Confirm();
        order.Ship();

        // Act
        Result<Order> result = order.Cancel([product]);

        // Assert: nothing changes; the stock stays reserved.
        Error expected = Errors.Orders.CannotBeCancelled(OrderStatus.Shipped);
        result.Errors.Should().ContainSingle().Which.Should().Be(expected);
        order.Status.Should().Be(OrderStatus.Shipped);
        product.StockQuantity.Should().Be(8);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Cancel_Twice_Should_Give_The_Stock_Back_Only_Once()
    {
        // Arrange
        Product product = TestData.Product(stock: 10);
        Order order = TestData.PendingOrder(product);
        order.Cancel([product]);

        // Act
        Result<Order> result = order.Cancel([product]);

        // Assert
        Error expected =
            Errors.Orders.CannotBeCancelled(OrderStatus.Cancelled);
        result.Errors.Should().ContainSingle().Which.Should().Be(expected);
        product.StockQuantity.Should().Be(10);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Cancel_Without_A_Product_Of_The_Order_Should_Change_Nothing()
    {
        // Arrange: the order has PROD-001 and PROD-002; only one is passed.
        Product keyboard = TestData.Product("PROD-001", stock: 10);
        Product mouse = TestData.Product("PROD-002", stock: 10);
        List<RequestedItem> requested =
            [new("PROD-001", 1), new("PROD-002", 1)];
        Order order = TestData.Place(
            TestData.CustomerId,
            requested,
            [keyboard, mouse]).Value;

        // Act
        Func<Result<Order>> act = () => order.Cancel([keyboard]);

        // Assert
        act.Should().Throw<InvalidOperationException>();
        order.Status.Should().Be(OrderStatus.Pending);
        keyboard.StockQuantity.Should().Be(9);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Restore_Should_Rebuild_The_Order_Without_Raising_Events()
    {
        // Arrange
        OrderId id = OrderId.FromNumber(10001);
        List<OrderItem> orderItems =
            [OrderItem.Restore("PROD-001", 2, 50.00m),
             OrderItem.Restore("PROD-002", 1, 25.50m)];

        // Act
        Order order = Order.Restore(
            id,
            TestData.CustomerId,
            OrderStatus.Confirmed,
            TestData.Now,
            orderItems);

        // Assert
        order.Id.Should().Be(id);
        order.Status.Should().Be(OrderStatus.Confirmed);
        order.TotalAmount.Should().Be(125.50m);
        order.GetDomainEvents().Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Orders_Are_Equal_Only_When_They_Have_The_Same_Id()
    {
        // Arrange
        Order order = TestData.PendingOrder(TestData.Product());
        Order other = TestData.PendingOrder(TestData.Product());
        Order sameOrder = Order.Restore(
            order.Id,
            order.CustomerId,
            order.Status,
            order.CreatedAt,
            order.Items);

        // Assert
        order.Should().NotBe(other);
        (order == other).Should().BeFalse();
        order.Should().Be(sameOrder);
        (order == sameOrder).Should().BeTrue();
    }
}
