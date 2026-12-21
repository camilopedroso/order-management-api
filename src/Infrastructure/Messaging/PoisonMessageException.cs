namespace OrderManagement.Infrastructure.Messaging;

/// <summary>
///     A message that will fail every time, however often it is tried: an
///     invalid order id, an order that does not exist.
/// </summary>
/// <remarks>
///     Why a type of its own: the host sends it straight to the
///     dead-letter queue, instead of using up the retries on it. Invalid
///     JSON (a <c>JsonException</c>) is treated the same way.
/// </remarks>
internal sealed class PoisonMessageException(string message)
    : Exception(message);
