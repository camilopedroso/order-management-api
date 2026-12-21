namespace OrderManagement.Contracts.Orders;

/// <summary>
///     The body of <c>POST /api/orders</c>, as in the assessment's example.
/// </summary>
/// <remarks>
///     Why the idempotency key is not here: it goes in the
///     <c>Idempotency-Key</c> header, the convention of public APIs (such
///     as Stripe's), so the body stays exactly the example's.
/// </remarks>
/// <param name="CustomerId">
///     Must be the customer of the access token; another one is a 403.
/// </param>
/// <param name="Items">One or more products, each with a quantity.</param>
public sealed record PlaceOrderRequest(
    string? CustomerId,
    IReadOnlyList<PlaceOrderItemRequest>? Items);

/// <summary>One product of a <see cref="PlaceOrderRequest"/>.</summary>
public sealed record PlaceOrderItemRequest(string? ProductId, int Quantity);
