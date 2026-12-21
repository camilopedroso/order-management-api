namespace OrderManagement.Contracts.Orders;

/// <summary>
///     One order in a customer's list: the order without its items.
/// </summary>
/// <remarks>
///     Why without the items: a page does not have to carry every line of
///     every order; <c>GET /api/orders/{id}</c> shows them.
/// </remarks>
/// <param name="Id">The order id: ORD-10001.</param>
/// <param name="CustomerId">The customer who placed the order.</param>
/// <param name="Status">
///     Pending, Confirmed, Shipped, Cancelled or PaymentRejected.
/// </param>
/// <param name="TotalAmount">The total of the order.</param>
/// <param name="CreatedAt">When the order was placed, in UTC.</param>
/// <param name="ItemCount">How many lines the order has.</param>
public sealed record OrderSummaryResponse(
    string Id,
    string CustomerId,
    string Status,
    decimal TotalAmount,
    DateTime CreatedAt,
    int ItemCount);
