namespace OrderManagement.Application.Common.Exceptions;

/// <summary>
///     Thrown by the persistence layer when saving would break a uniqueness
///     constraint (a unique index). Lets the Application react to it without
///     depending on a specific database provider.
/// </summary>
/// <remarks>
///     Where it is used: <c>PlaceOrderCommandHandler</c> catches it when two
///     requests with the same idempotency key race each other.
/// </remarks>
public sealed class UniqueConstraintViolationException(
    string message,
    Exception innerException) : Exception(message, innerException);
