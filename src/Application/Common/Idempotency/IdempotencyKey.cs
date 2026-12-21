namespace OrderManagement.Application.Common.Idempotency;

/// <summary>
///     What makes a create request repeatable without creating a second
///     order: the key the client sent in the <c>Idempotency-Key</c> header,
///     and a fingerprint of the request it came with.
/// </summary>
/// <remarks>
///     Why it is not in the domain: it belongs to the request, not to the
///     business. It is saved on the order's row, with a unique index on
///     (customer id, key), so that the database refuses a second order with
///     the same key even when two requests arrive at the same time.
/// </remarks>
/// <param name="Key">The key, as the client sent it.</param>
/// <param name="RequestHash">
///     The fingerprint of the request (see <c>RequestFingerprint</c>): a
///     repeated key with a different request is an error, not a replay.
/// </param>
public sealed record IdempotencyKey(string Key, string RequestHash)
{
    /// <summary>
    ///     Room for a GUID (36 characters) or any other key a client may
    ///     generate.
    /// </summary>
    public const int MaxLength = 100;

    /// <summary>A SHA-256 hash, written as 64 hexadecimal characters.</summary>
    public const int RequestHashLength = 64;
}
