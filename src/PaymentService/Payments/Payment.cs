namespace OrderManagement.PaymentService.Payments;

/// <summary>
///     A row of <c>[Payments].[Payments]</c>: the answer the provider gave to
///     the charge of one order.
/// </summary>
/// <remarks>
///     Why it is stored: it is the record of what was charged (or refused),
///     and the guard against charging the same order twice. The unique index
///     on <see cref="OrderId"/> holds even if a second message for the same
///     order ever arrives with another id.
///     Why a plain class, and not an aggregate as in the orders service: a
///     payment is written once and never changes, so there is no rule to
///     protect after it is created.
/// </remarks>
internal sealed class Payment
{
    /// <summary>Room for <c>ORD-</c> followed by any bigint.</summary>
    public const int OrderIdMaxLength = 32;

    /// <summary>The same limit as the orders service.</summary>
    public const int CustomerIdMaxLength = 50;

    /// <summary>The longest reason, with room to spare.</summary>
    public const int ReasonMaxLength = 500;

    /// <summary>
    ///     A version 7 Guid: it starts with the time, so the ids grow.
    /// </summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>
    ///     The order, as the orders service writes it: ORD-10001.
    /// </summary>
    public required string OrderId { get; init; }

    public required string CustomerId { get; init; }

    /// <summary>The order's total, the amount charged.</summary>
    public decimal Amount { get; init; }

    public PaymentStatus Status { get; init; }

    /// <summary>Why it was rejected; null when approved.</summary>
    public string? Reason { get; init; }

    /// <summary>When the provider answered, in UTC.</summary>
    public DateTime ProcessedAt { get; init; }
}

/// <summary>The provider's answer.</summary>
internal enum PaymentStatus
{
    Approved,
    Rejected
}
