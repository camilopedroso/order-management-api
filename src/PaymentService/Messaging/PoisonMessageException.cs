namespace OrderManagement.PaymentService.Messaging;

/// <summary>
///     A message that will fail every time, however often it is tried: an
///     order without an id, a total that is not positive.
/// </summary>
/// <remarks>
///     Why a type of its own: the host sends it straight to the
///     dead-letter queue, instead of using up the retries on it. Invalid
///     JSON (a <c>JsonException</c>) is treated the same way.
/// </remarks>
internal sealed class PoisonMessageException(string message)
    : Exception(message);
