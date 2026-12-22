using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace OrderManagement.Infrastructure.PaymentDeadline;

/// <summary>
///     How long an order may wait for its payment, from the
///     <c>PaymentDeadline</c> section of the appsettings.
/// </summary>
/// <param name="Timeout">
///     Counted from the creation of the order. It should be longer than all
///     the attempts of the payment service together (about 2 min 35 s), or
///     it cancels orders that could still be paid.
/// </param>
internal sealed record PaymentDeadlineSettings(TimeSpan Timeout)
{
    public const string TimeoutKey = "PaymentDeadline:Timeout";

    /// <summary>The value when the setting is missing.</summary>
    public static PaymentDeadlineSettings Default { get; } =
        new(TimeSpan.FromMinutes(3));

    /// <exception cref="InvalidOperationException">
    ///     Not a positive time: the service does not start, instead of
    ///     cancelling orders at the wrong moment.
    /// </exception>
    public static PaymentDeadlineSettings Read(IConfiguration configuration)
    {
        string? text = configuration[TimeoutKey];
        if (text is null)
        {
            return Default;
        }

        bool parsed = TimeSpan.TryParse(
            text, CultureInfo.InvariantCulture, out TimeSpan timeout);
        bool isValid = parsed && timeout > TimeSpan.Zero;
        if (!isValid)
        {
            throw new InvalidOperationException(
                $"'{TimeoutKey}' must be a positive time, such as "
                    + $"00:03:00 (it was '{text}').");
        }

        PaymentDeadlineSettings settings = new(timeout);
        return settings;
    }
}
