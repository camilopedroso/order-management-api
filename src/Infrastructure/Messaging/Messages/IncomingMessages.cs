namespace OrderManagement.Infrastructure.Messaging.Messages;

// The messages the orders service receives, from the payment and warehouse
// services.
// Why copies, and not a shared library: each service keeps its own records
// of the few messages it reads (see docs/decisions.md). Only the fields
// this service uses are declared; the JSON may carry more.

/// <summary>The payment service charged the order.</summary>
/// <param name="OrderId">ORD-10001.</param>
internal sealed record PaymentApprovedMessage(string OrderId);

/// <summary>The payment service refused the order's payment.</summary>
/// <param name="OrderId">ORD-10001.</param>
/// <param name="Reason">Why, in words, for the logs.</param>
internal sealed record PaymentRejectedMessage(string OrderId, string Reason);

/// <summary>The warehouse service shipped the order.</summary>
/// <param name="OrderId">ORD-10001.</param>
internal sealed record OrderShippedMessage(string OrderId);
