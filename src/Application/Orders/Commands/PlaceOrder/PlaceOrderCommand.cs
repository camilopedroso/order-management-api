using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Orders.Commands.PlaceOrder;

/// <summary>Places an order for a customer.</summary>
/// <remarks>
///     The Application's own input, separate from the HTTP contract: the
///     endpoint builds it from the request body and the
///     <c>Idempotency-Key</c> header, so the HTTP shape can change without
///     touching the use case.
/// </remarks>
/// <param name="IdempotencyKey">
///     The key the client sends with every attempt of the same order. A
///     repeated key returns the order already created instead of a new one.
/// </param>
/// <param name="CustomerId">Who is placing the order.</param>
/// <param name="Items">The items, as the client sent them.</param>
public sealed record PlaceOrderCommand(
    string IdempotencyKey,
    string CustomerId,
    IReadOnlyList<PlaceOrderItem> Items) : ICommand<Result<PlacedOrder>>
{
    /// <summary>
    ///     The most items one order may have. An assumption (the assessment
    ///     sets no limit) that keeps a single request from loading thousands
    ///     of products.
    /// </summary>
    public const int MaxItems = 100;

    /// <summary>
    ///     The most units of one item. An assumption too, against a typo
    ///     (or an attack) that would reserve the whole stock.
    /// </summary>
    public const int MaxQuantityPerItem = 1000;
}

/// <summary>One item of a <see cref="PlaceOrderCommand"/>.</summary>
public sealed record PlaceOrderItem(string ProductId, int Quantity);

/// <summary>
///     The outcome of a <see cref="PlaceOrderCommand"/>: the order, and
///     whether it was created now or by an earlier request with the same
///     idempotency key.
/// </summary>
/// <param name="Order">The order.</param>
/// <param name="IsReplay">
///     True when the key was already used, with the same request: nothing
///     was created, and the API answers 200 instead of 201.
/// </param>
public sealed record PlacedOrder(OrderDto Order, bool IsReplay);
