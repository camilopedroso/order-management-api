using OrderManagement.Application.Orders.Commands.PlaceOrder;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Application.UnitTests;

/// <summary>
///     Requests, products and orders ready for the tests, with the values of
///     the assessment's example.
/// </summary>
internal static class TestData
{
    public const string CustomerId = "CUST-1001";
    public const string IdempotencyKey = "6f1c2a52-6a0e-4b8e-9d5c-3c1f0a7e9b21";

    public static readonly DateTimeOffset Now =
        new(2026, 11, 27, 14, 0, 0, TimeSpan.Zero);

    public static readonly OrderId OrderId = OrderId.FromNumber(10001);

    public static PlaceOrderCommand PlaceOrderCommand()
    {
        List<PlaceOrderItem> orderItems =
            [new("PROD-001", 2), new("PROD-002", 1)];
        PlaceOrderCommand command = new(IdempotencyKey, CustomerId, orderItems);

        return command;
    }

    public static Product Product(string id, int stock = 10)
    {
        Product product = Domain.ProductAggregate.Product
            .Create(id, $"Product {id}", 50.00m, stock)
            .Value;

        return product;
    }

    /// <summary>
    ///     A pending order of 2 × PROD-001, placed with the product given, so
    ///     the test can look at its stock afterwards.
    /// </summary>
    public static Order PendingOrder(Product product)
    {
        List<RequestedItem> orderItems = [new(product.Id, 2)];
        Order order = Order
            .Place(OrderId, CustomerId, orderItems, [product], Now)
            .Value;

        return order;
    }
}
