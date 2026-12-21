using System.Globalization;

namespace OrderManagement.PaymentService.Simulation;

/// <summary>
///     How the simulated payment provider behaves. The initial values come
///     from the <c>Simulation</c> section of the appsettings; in
///     Development, <c>PUT /api/simulation</c> changes them with the service
///     running.
/// </summary>
/// <param name="DeclineAbove">
///     Payments above this amount are rejected, as a card limit would
///     reject them; null rejects none. A rejection is a business answer: it
///     becomes a <c>payment.rejected</c> message, and the order gives its
///     stock back.
/// </param>
/// <param name="TransientFailureRate">
///     The fraction of payments that fail as if the provider were down, from
///     0 (none) to 1 (all), drawn one by one. A transient failure is not an
///     answer: the message goes to a retry queue and is tried again later.
/// </param>
internal sealed record SimulationSettings(
    decimal? DeclineAbove,
    double TransientFailureRate)
{
    public const string SectionName = "Simulation";

    /// <summary>Approves every payment, and never fails.</summary>
    public static SimulationSettings ApproveAll { get; } = new(null, 0.0);

    /// <summary>
    ///     The errors of each field, grouped as in a
    ///     <c>ValidationProblemDetails</c>; empty when all are valid.
    /// </summary>
    /// <remarks>
    ///     The keys are the names of the JSON body (camelCase), so a client
    ///     sees which of its own fields is wrong.
    /// </remarks>
    public Dictionary<string, string[]> Validate()
    {
        Dictionary<string, string[]> errors = [];

        if (DeclineAbove is < 0)
        {
            string limit =
                DeclineAbove.Value.ToString(CultureInfo.InvariantCulture);
            errors["declineAbove"] =
                [$"The limit must not be negative (it was {limit})."];
        }

        // "is not (>= 0 and <= 1)" also refuses NaN, which "< 0 or > 1"
        // would let through.
        if (TransientFailureRate is not (>= 0.0 and <= 1.0))
        {
            errors["transientFailureRate"] =
                ["The rate must be between 0 and 1."];
        }

        return errors;
    }
}
