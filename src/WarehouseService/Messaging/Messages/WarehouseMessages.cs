namespace OrderManagement.WarehouseService.Messaging.Messages;

// The messages of the warehouse service: the two it reads, from the orders
// service, and the one it publishes.
// Why copies, and not a shared library: each service keeps its own records
// of the few messages it reads and writes (see docs/decisions.md). Only
// the fields this service uses are declared; the JSON may carry more.

/// <summary>
///     Saga, step 3a → 4: the payment was approved; the warehouse prepares
///     the shipment.
/// </summary>
/// <param name="OrderId">ORD-10001.</param>
internal sealed record OrderConfirmedMessage(string OrderId);

/// <summary>
///     Not a saga step: the customer cancelled; the warehouse drops a
///     shipment it may be preparing.
/// </summary>
/// <param name="OrderId">ORD-10001.</param>
internal sealed record OrderCancelledMessage(string OrderId);

/// <summary>
///     Saga, step 4 → 5: the goods left; the order becomes Shipped.
/// </summary>
/// <param name="OrderId">ORD-10001.</param>
internal sealed record OrderShippedMessage(string OrderId);
