using FluentAssertions;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Models;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.OrderAggregate.Events;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Domain.UnitTests.Orders;

public class OrderPlaceTests
{
    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Calculate_The_Totals_From_The_Product_Prices()
    {
        // Arrange: the assessment's example.
        Product keyboard = TestData.Product("PROD-001", price: 50.00m);
        Product mouse = TestData.Product("PROD-002", price: 50.00m);
        List<RequestedItem> requested =
            [new("PROD-001", 2), new("PROD-002", 1)];

        // Act
        Result<Order> result = TestData.Place(
            TestData.CustomerId, requested, [keyboard, mouse]);

        // Assert
        result.IsError.Should().BeFalse();
        Order order = result.Value;
        order.TotalAmount.Should().Be(150.00m);
        order.Items.Should().BeEquivalentTo([
            new { ProductId = "PROD-001", Quantity = 2, UnitPrice = 50.00m,
                  Subtotal = 100.00m },
            new { ProductId = "PROD-002", Quantity = 1, UnitPrice = 50.00m,
                  Subtotal = 50.00m }]);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Create_A_Pending_Order_With_The_Given_Id()
    {
        // Arrange
        Product product = TestData.Product();
        List<RequestedItem> requested = [new("PROD-001", 1)];

        OrderId id = TestData.NextOrderId();

        // Act
        Order order = Order.Place(
            id, " CUST-1001 ", requested, [product], TestData.Now).Value;

        // Assert
        order.Id.Should().Be(id);
        order.CustomerId.Should().Be("CUST-1001");
        order.Status.Should().Be(OrderStatus.Pending);
        order.CreatedAt.Should().Be(TestData.Now);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Reserve_The_Stock()
    {
        // Arrange
        Product keyboard = TestData.Product("PROD-001", stock: 10);
        Product mouse = TestData.Product("PROD-002", stock: 5);
        List<RequestedItem> requested =
            [new("PROD-001", 2), new("PROD-002", 5)];

        // Act
        TestData.Place(
            TestData.CustomerId, requested, [keyboard, mouse]);

        // Assert
        keyboard.StockQuantity.Should().Be(8);
        mouse.StockQuantity.Should().Be(0);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Raise_OrderCreatedDomainEvent()
    {
        // Arrange
        Product product = TestData.Product();

        // Act
        Order order = TestData.PendingOrder(product);

        // Assert
        IReadOnlyList<IDomainEvent> events = order.GetDomainEvents();
        OrderCreatedDomainEvent expected =
            new(order.Id.Number, TestData.CustomerId, 100.00m);
        events.Should().ContainSingle().Which.Should().Be(expected);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void ClearDomainEvents_Should_Remove_The_Raised_Events()
    {
        // Arrange
        Order order = TestData.PendingOrder(TestData.Product());

        // Act
        order.ClearDomainEvents();

        // Assert
        order.GetDomainEvents().Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Find_The_Products_Ignoring_Case()
    {
        // Arrange
        Product product = TestData.Product("PROD-001");
        List<RequestedItem> requested = [new("prod-001", 1)];

        // Act
        Order order = TestData.Place(
            TestData.CustomerId, requested, [product]).Value;

        // Assert: the id as the catalog writes it.
        order.Items.Should().ContainSingle()
            .Which.ProductId.Should().Be("PROD-001");
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Add_Up_The_Items_Of_The_Same_Product()
    {
        // Arrange: PROD-001 twice, once in lower case, like two clicks on
        // "add to cart".
        Product keyboard = TestData.Product("PROD-001", stock: 10);
        Product mouse = TestData.Product("PROD-002", stock: 10);
        List<RequestedItem> requested =
            [new("PROD-001", 1), new("PROD-002", 1), new("prod-001", 2)];

        // Act
        Order order = TestData.Place(
            TestData.CustomerId, requested, [keyboard, mouse]).Value;

        // Assert: one item per product, in the order they first appeared.
        order.Items.Should().BeEquivalentTo(
            [
                new { ProductId = "PROD-001", Quantity = 3 },
                new { ProductId = "PROD-002", Quantity = 1 }
            ],
            options => options.WithStrictOrdering());
        order.TotalAmount.Should().Be(200.00m);
        keyboard.StockQuantity.Should().Be(7);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Check_The_Stock_Against_The_Added_Up_Quantity()
    {
        // Arrange: each item fits the stock, but not the two together.
        Product product = TestData.Product("PROD-001", stock: 3);
        List<RequestedItem> requested =
            [new("PROD-001", 2), new("PROD-001", 2)];

        // Act
        Result<Order> result =
            TestData.Place(TestData.CustomerId, requested, [product]);

        // Assert
        result.Errors.Should().ContainSingle().Which.Should().Be(
            Errors.Products.InsufficientStock("PROD-001"));
        product.StockQuantity.Should().Be(3);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Not_Overflow_When_Adding_Up_Huge_Quantities()
    {
        // Arrange
        Product product = TestData.Product("PROD-001", stock: 10);
        List<RequestedItem> requested =
            [new("PROD-001", int.MaxValue), new("PROD-001", int.MaxValue)];

        // Act
        Result<Order> result =
            TestData.Place(TestData.CustomerId, requested, [product]);

        // Assert
        result.Errors.Should().ContainSingle().Which.Should().Be(
            Errors.Products.InsufficientStock("PROD-001"));
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Refuse_An_Order_Without_Items()
    {
        // Act
        Result<Order> result =
            TestData.Place(TestData.CustomerId, [], []);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(Errors.Orders.NoItems);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Return_Every_Input_Error_With_Its_Field()
    {
        // Arrange
        Product product = TestData.Product("PROD-001");
        List<RequestedItem> requested =
        [
            new("PROD-001", 0),
            new("PROD-001", 1),
            new("PROD-404", 1),
            new(" ", 1)
        ];

        // Act
        Result<Order> result =
            TestData.Place(" ", requested, [product]);

        // Assert
        result.Errors.Should().BeEquivalentTo([
            Errors.Orders.InvalidCustomerId,
            Errors.Orders.InvalidQuantity("Items[0].Quantity"),
            Errors.Products.NotFound("PROD-404", "Items[2].ProductId"),
            Errors.Orders.MissingProductId("Items[3].ProductId")]);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Refuse_A_Customer_Id_That_Is_Too_Long()
    {
        // Arrange
        Product product = TestData.Product();
        string longId = new('C', Order.CustomerIdMaxLength + 1);
        List<RequestedItem> requested = [new("PROD-001", 1)];

        // Act
        Result<Order> result =
            TestData.Place(longId, requested, [product]);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(Errors.Orders.InvalidCustomerId);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Report_Every_Product_Without_Stock()
    {
        // Arrange
        Product keyboard = TestData.Product("PROD-001", stock: 1);
        Product mouse = TestData.Product("PROD-002", stock: 1);
        Product monitor = TestData.Product("PROD-003", stock: 1);
        List<RequestedItem> requested =
            [new("PROD-001", 2), new("PROD-002", 1), new("PROD-003", 5)];

        // Act
        Result<Order> result = TestData.Place(
            TestData.CustomerId,
            requested,
            [keyboard, mouse, monitor]);

        // Assert
        result.Errors.Should().BeEquivalentTo([
            Errors.Products.InsufficientStock("PROD-001"),
            Errors.Products.InsufficientStock("PROD-003")]);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Reserve_Nothing_When_Any_Product_Lacks_Stock()
    {
        // Arrange
        Product keyboard = TestData.Product("PROD-001", stock: 10);
        Product mouse = TestData.Product("PROD-002", stock: 1);
        List<RequestedItem> requested =
            [new("PROD-001", 2), new("PROD-002", 3)];

        // Act
        TestData.Place(
            TestData.CustomerId, requested, [keyboard, mouse]);

        // Assert: all or nothing.
        keyboard.StockQuantity.Should().Be(10);
        mouse.StockQuantity.Should().Be(1);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Place_Should_Not_Check_The_Stock_When_The_Input_Is_Invalid()
    {
        // Arrange: no stock for PROD-001, and an invalid customer.
        Product product = TestData.Product("PROD-001", stock: 0);
        List<RequestedItem> requested = [new("PROD-001", 1)];

        // Act
        Result<Order> result =
            TestData.Place(" ", requested, [product]);

        // Assert: only the input error; the 400 comes before the 409.
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(Errors.Orders.InvalidCustomerId);
    }
}
