namespace OrderManagement.Application.Orders;

/// <summary>
///     One order in a customer's list: the order without its items.
/// </summary>
/// <remarks>
///     Why without the items: a page of 20 orders does not have to carry
///     every line of every order; the client opens an order
///     (<c>GET /api/orders/{id}</c>) to see them. <see cref="ItemCount"/>
///     still tells how many there are.
/// </remarks>
public sealed record OrderSummaryDto(
    string Id,
    string CustomerId,
    string Status,
    decimal TotalAmount,
    DateTimeOffset CreatedAt,
    int ItemCount);
