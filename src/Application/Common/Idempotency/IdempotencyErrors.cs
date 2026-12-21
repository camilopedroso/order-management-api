using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Common.Idempotency;

/// <summary>The errors of the <c>Idempotency-Key</c> header.</summary>
public static class IdempotencyErrors
{
    public static Error InvalidKey
    {
        get
        {
            string description =
                "The Idempotency-Key header is required and must have at "
                + $"most {IdempotencyKey.MaxLength} characters.";
            Error error = Error.Validation(
                "Idempotency.InvalidKey", description, "Idempotency-Key");

            return error;
        }
    }

    /// <summary>
    ///     The key was already used by this customer for a different
    ///     request. Failure (422): the request is well formed, but reusing a
    ///     key for another order is a mistake of the client, and repeating
    ///     it will never succeed.
    /// </summary>
    public static Error KeyReused
    {
        get
        {
            Error error = Error.Failure(
                "Idempotency.KeyReused",
                "This Idempotency-Key was already used for a different "
                + "request. Use a new key for a new order.");

            return error;
        }
    }
}
