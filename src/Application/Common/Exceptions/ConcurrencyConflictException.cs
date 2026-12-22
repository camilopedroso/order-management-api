namespace OrderManagement.Application.Common.Exceptions;

/// <summary>
///     Thrown by the persistence layer when the data changed between being
///     read and being saved, in a way that prevents the save.
/// </summary>
/// <remarks>
///     When: another request changed the same order (a cancel while its
///     payment is approved), or other orders took the last units of a
///     product. Two orders for the same product do not conflict while there
///     is stock for both.
///     Why the order is not locked when it is read: conflicts are rare, and
///     a lock would make every request for it wait in line.
///     The transaction was rolled back, so nothing was saved; the handlers
///     turn it into a 409, and the client can retry safely with the same
///     idempotency key.
/// </remarks>
public sealed class ConcurrencyConflictException(
    string message,
    Exception? innerException = null) : Exception(message, innerException);
