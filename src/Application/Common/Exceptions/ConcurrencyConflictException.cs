namespace OrderManagement.Application.Common.Exceptions;

/// <summary>
///     Thrown by the persistence layer when a row changed between being read
///     and being saved (optimistic concurrency): for example, two orders
///     reserving the last units of the same product at the same time.
/// </summary>
/// <remarks>
///     Why optimistic, and not a lock: conflicts are rare, and a pessimistic
///     lock would hold the product's row for the whole transaction, making
///     every other order for that product wait in line.
///     The transaction was rolled back, so nothing was saved; the handlers
///     turn it into a 409, and the client can retry safely with the same
///     idempotency key.
/// </remarks>
public sealed class ConcurrencyConflictException(
    string message,
    Exception innerException) : Exception(message, innerException);
