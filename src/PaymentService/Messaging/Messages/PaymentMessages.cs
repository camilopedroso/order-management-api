namespace OrderManagement.PaymentService.Messaging.Messages;

// The messages of the payment service: the one it reads, from the orders
// service, and the two it publishes, its answers.
// Why copies, and not a shared library: each service keeps its own records
// of the few messages it reads and writes (see docs/decisions.md). Only
// the fields this service uses are declared; the JSON may carry more.

/// <summary>
///     Saga, step 1 → 2: an order was placed and its stock reserved; this
///     service charges <see cref="TotalAmount"/>.
/// </summary>
/// <param name="OrderId">ORD-10001.</param>
/// <param name="CustomerId">Who pays.</param>
/// <param name="TotalAmount">The order's total, computed by the orders
/// service from the product prices.</param>
internal sealed record OrderCreatedMessage(
    string OrderId,
    string CustomerId,
    decimal TotalAmount);

/// <summary>
///     Saga, step 2 → 3a: the payment was approved; the order is confirmed.
/// </summary>
/// <param name="OrderId">ORD-10001.</param>
internal sealed record PaymentApprovedMessage(string OrderId);

/// <summary>
///     Saga, step 2 → 3b: the payment was rejected; the order gives its
///     stock back (the compensation).
/// </summary>
/// <param name="OrderId">ORD-10001.</param>
/// <param name="Reason">Why, in words, for the logs.</param>
internal sealed record PaymentRejectedMessage(string OrderId, string Reason);
