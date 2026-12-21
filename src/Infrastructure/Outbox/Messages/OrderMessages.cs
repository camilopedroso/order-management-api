namespace OrderManagement.Infrastructure.Outbox.Messages;

// The messages the orders service publishes: the contract with the payment
// and warehouse services.
// Why separate from the domain events: a domain event is an internal
// detail and may change with the code; a message is a public contract,
// read by other services, and changes only with care.
// Why the services do not share a library of messages: a shared library
// couples their deployments (a change forces all of them to update). Each
// service keeps its own copy of the few records it reads.
// Why the id is a string (ORD-10001): it is the id the customer and the
// other services see; the number is a detail of this database.

/// <summary>
///     Saga, step 1 → 2: an order was placed and its stock reserved; the
///     payment service charges <see cref="TotalAmount"/>.
/// </summary>
internal sealed record OrderCreatedMessage(
    string OrderId,
    string CustomerId,
    decimal TotalAmount);

/// <summary>
///     Saga, step 3a → 4: the payment was approved; the warehouse prepares
///     the shipment.
/// </summary>
internal sealed record OrderConfirmedMessage(string OrderId);

/// <summary>
///     Not a saga step: the customer cancelled; the warehouse drops a
///     shipment it may be preparing.
/// </summary>
internal sealed record OrderCancelledMessage(string OrderId);
