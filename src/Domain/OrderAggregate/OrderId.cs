using System.Globalization;

namespace OrderManagement.Domain.OrderAggregate;

/// <summary>
///     The identity of an order, written as in the assessment's example:
///     <c>ORD-10001</c>. A value object: two ids are equal when they have
///     the same number.
/// </summary>
/// <remarks>
///     Why a number and not a Guid: the assessment shows ids like
///     ORD-10001, which people can read and say on the phone. The number is
///     what is stored (a bigint key); the prefix is only how it is written.
///     Where the number comes from: a database sequence, read by the
///     Application before the order is placed (the domain has no database).
///     A trade-off: sequential ids can be guessed, so reading an order must
///     never rely on the id being secret.
/// </remarks>
public sealed record OrderId
{
    public const string Prefix = "ORD-";

    private OrderId(long number)
    {
        Number = number;
    }

    /// <summary>The number after the prefix: 10001 for ORD-10001.</summary>
    public long Number { get; }

    /// <summary>
    ///     The id with the given number, which the database sequence
    ///     produced.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="number"/> is not positive: a bug of the caller.
    /// </exception>
    public static OrderId FromNumber(long number)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);

        OrderId id = new(number);
        return id;
    }

    /// <summary>
    ///     Reads an id as a client writes it, for example in the URL of
    ///     <c>GET /api/orders/{id}</c>.
    /// </summary>
    /// <remarks>
    ///     The prefix ignores case, like the product ids: "ord-10001" is
    ///     ORD-10001. Only the canonical number is accepted: "ORD-010001" and
    ///     "ORD-+10001" are not ids.
    /// </remarks>
    /// <returns>
    ///     False when <paramref name="text"/> is not an order id.
    /// </returns>
    public static bool TryParse(string? text, out OrderId? id)
    {
        id = null;

        bool hasPrefix = text is not null
            && text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

        if (!hasPrefix)
        {
            return false;
        }

        string digits = text![Prefix.Length..];

        // NumberStyles.None: digits only, no sign, no spaces.
        bool isNumber = long.TryParse(
            digits,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out long number);

        // The number written back must match: this refuses leading zeros,
        // so each order has a single way of being written.
        string canonicalDigits =
            number.ToString(CultureInfo.InvariantCulture);
        bool isCanonical = isNumber && number > 0 && digits == canonicalDigits;

        if (!isCanonical)
        {
            return false;
        }

        id = new OrderId(number);
        return true;
    }

    /// <summary>The id as clients see it: ORD-10001.</summary>
    public override string ToString()
    {
        string text = Prefix
            + Number.ToString(CultureInfo.InvariantCulture);

        return text;
    }
}
