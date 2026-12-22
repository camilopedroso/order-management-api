using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace OrderManagement.Application.Orders;

/// <summary>
///     A position in a customer's list of orders: the last order the client
///     received. The next page starts right after it.
/// </summary>
/// <remarks>
///     Why two values: the list is sorted by creation time, and the number
///     of the order breaks the ties, so together they name a single place.
///     Why the client gets it encoded: it must send the cursor back as it
///     came, without depending on what is inside, which may change.
///     Is it a secret? No: it only says where to start reading. The orders
///     are always the ones of the token's customer.
/// </remarks>
/// <param name="CreatedAt">When that order was created.</param>
/// <param name="Number">Its number: 10001 for ORD-10001.</param>
public sealed record OrderCursor(DateTimeOffset CreatedAt, long Number)
{
    private const char Separator = '.';

    /// <summary>The cursor as a text that is safe in a URL.</summary>
    public string Encode()
    {
        // Ticks, and not a formatted date: exact to the last digit that
        // the database stores.
        long ticks = CreatedAt.UtcTicks;
        string text = string.Create(
            CultureInfo.InvariantCulture, $"{ticks}{Separator}{Number}");
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        string encoded = Base64Url.EncodeToString(bytes);
        return encoded;
    }

    /// <returns>
    ///     The cursor, or <see langword="null"/> when the text did not come
    ///     from <see cref="Encode"/>.
    /// </returns>
    public static OrderCursor? TryDecode(string encoded)
    {
        if (!Base64Url.IsValid(encoded))
        {
            return null;
        }

        byte[] bytes = Base64Url.DecodeFromChars(encoded);
        string text = Encoding.UTF8.GetString(bytes);
        string[] parts = text.Split(Separator);
        if (parts.Length != 2)
        {
            return null;
        }

        bool hasTicks = TryParse(parts[0], out long ticks);
        bool hasNumber = TryParse(parts[1], out long number);
        bool isValid = hasTicks
            && hasNumber
            && ticks <= DateTimeOffset.MaxValue.Ticks;
        if (!isValid)
        {
            return null;
        }

        DateTimeOffset createdAt = new(ticks, TimeSpan.Zero);
        OrderCursor cursor = new(createdAt, number);
        return cursor;
    }

    // Digits only: no sign, no spaces.
    private static bool TryParse(string text, out long value)
    {
        bool parsed = long.TryParse(
            text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
        return parsed;
    }
}
