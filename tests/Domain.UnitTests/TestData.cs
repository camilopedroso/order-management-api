using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Domain.UnitTests;

/// <summary>
///     Products and orders ready for the tests, with the values of the
///     assessment's example (two products at 50.00).
/// </summary>
internal static class TestData
{
    public const string CustomerId = "CUST-1001";

    public static readonly DateTimeOffset Now =
        new(2026, 11, 27, 14, 0, 0, TimeSpan.Zero);

    // Plays the database sequence: each order of a test run gets its own
    // number, from 10001 on.
    private static long s_lastOrderNumber = 10000;

    public static OrderId NextOrderId()
    {
        long number = Interlocked.Increment(ref s_lastOrderNumber);
        OrderId id = OrderId.FromNumber(number);

        return id;
    }

    /// <summary>
    ///     <see cref="Order.Place"/> with a new id, at <see cref="Now"/>.
    /// </summary>
    public static Result<Order> Place(
        string customerId,
        IReadOnlyList<RequestedItem> requestedItems,
        IReadOnlyCollection<Product> products)
    {
        OrderId id = NextOrderId();
        Result<Order> result =
            Order.Place(id, customerId, requestedItems, products, Now);

        return result;
    }

    public static Product Product(
        string id = "PROD-001",
        decimal price = 50.00m,
        int stock = 10)
    {
        Product product = Domain.ProductAggregate.Product
            .Create(id, $"Product {id}", price, stock)
            .Value;

        return product;
    }

    /// <summary>
    ///     A pending order of 2 × PROD-001, placed with the products given,
    ///     so the test can look at their stock afterwards.
    /// </summary>
    public static Order PendingOrder(params Product[] products)
    {
        List<RequestedItem> orderItems = [new("PROD-001", 2)];
        Order order = Place(CustomerId, orderItems, products).Value;

        return order;
    }
}
