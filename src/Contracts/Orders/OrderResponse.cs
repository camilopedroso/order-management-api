namespace OrderManagement.Contracts.Orders;

/// <summary>
///     An order with its items, as in the assessment's example response.
/// </summary>
/// <param name="Id">The order id: ORD-10001.</param>
/// <param name="CustomerId">The customer who placed the order.</param>
/// <param name="Status">
///     Pending, Confirmed, Shipped, Cancelled or PaymentRejected.
/// </param>
/// <param name="TotalAmount">
///     Computed by the backend from the catalog's prices.
/// </param>
/// <param name="CreatedAt">
///     When the order was placed, in UTC: 2026-11-27T14:00:00Z.
/// </param>
/// <param name="Items">One line per product.</param>
public sealed record OrderResponse(
    string Id,
    string CustomerId,
    string Status,
    decimal TotalAmount,
    // A DateTime in UTC, and not a DateTimeOffset, so the JSON ends in
    // "Z", as in the assessment's example, instead of "+00:00". (A //
    // comment: the XML ones above are published in the API document.)
    DateTime CreatedAt,
    IReadOnlyList<OrderItemResponse> Items);

/// <summary>One line of an <see cref="OrderResponse"/>.</summary>
/// <param name="ProductId">The product: PROD-001.</param>
/// <param name="Quantity">How many units.</param>
/// <param name="UnitPrice">The price when the order was placed.</param>
/// <param name="Subtotal">Quantity × unit price.</param>
public sealed record OrderItemResponse(
    string ProductId,
    int Quantity,
    decimal UnitPrice,
    decimal Subtotal);
