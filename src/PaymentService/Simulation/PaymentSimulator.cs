using System.Collections.Concurrent;
using System.Globalization;

namespace OrderManagement.PaymentService.Simulation;

/// <summary>
///     The simulated payment provider: keeps the current behavior and
///     decides each charge. A singleton, so a change made by
///     <c>PUT /api/simulation</c> applies to every message after it.
/// </summary>
/// <remarks>
///     Why a simulation: the assessment has no real provider, and the saga
///     needs both answers (approved, rejected), and the failures that are
///     neither (the provider down), to show what each one does to the order.
///     Why no lock: the settings are an immutable record, replaced whole.
///     A charge always sees one coherent set, never a new limit with an old
///     failure rate.
///     Why it remembers its answers: real providers accept an idempotency
///     key, and answer a repeated key with the first answer instead of
///     charging again. See <see cref="Charge"/>.
/// </remarks>
internal sealed class PaymentSimulator(
    SimulationSettings initialSettings,
    ILogger<PaymentSimulator> logger)
{
    // volatile: written by the PUT and read by the consumer, on different
    // threads. Every read goes to memory, and never sees the new reference
    // before the record it points to is complete. Enough here because the
    // field is only ever replaced whole; a "read, change, write" would need
    // Interlocked or a lock.
    private volatile SimulationSettings _settings = initialSettings;

    // The answer given to each idempotency key. In memory, so a restart
    // forgets it: enough for a simulation. A real provider keeps it on its
    // side, where a restart of this service does not affect it.
    private readonly ConcurrentDictionary<string, ChargeResult> _answers =
        new();

    public SimulationSettings Settings => _settings;

    public void Change(SimulationSettings settings)
    {
        _settings = settings;

        logger.LogInformation(
            "Simulation changed: decline above {DeclineAbove}, transient "
                + "failure rate {TransientFailureRate}",
            settings.DeclineAbove,
            settings.TransientFailureRate);
    }

    /// <summary>
    ///     Charges an amount, as the provider would: at most once per
    ///     idempotency key.
    /// </summary>
    /// <remarks>
    ///     Why the key: the charge happens outside this service's database,
    ///     so no transaction covers both. If the service stops after the
    ///     charge and before its commit, nothing was saved here (neither the
    ///     payment nor the inbox row), and the message comes back. Without
    ///     the key, the customer would pay twice.
    ///     What happens with a repeated key: the first answer returns, even
    ///     if the settings changed since.
    ///     What happens with the provider down: nothing was charged, so
    ///     nothing is remembered, and the next attempt may succeed.
    /// </remarks>
    /// <param name="idempotencyKey">
    ///     The same for every attempt of the same charge.
    /// </param>
    /// <param name="amount">The amount to charge.</param>
    /// <returns>Approved, or rejected with the reason.</returns>
    /// <exception cref="PaymentProviderUnavailableException">
    ///     The draw of <see cref="SimulationSettings.TransientFailureRate"/>
    ///     failed: the provider is "down", and the charge may succeed later.
    /// </exception>
    public ChargeResult Charge(string idempotencyKey, decimal amount)
    {
        // A local copy: the whole charge uses the same settings, even if
        // they change in the middle.
        SimulationSettings settings = _settings;

        // NextDouble returns a value in [0, 1): a rate of 0 never fails,
        // a rate of 1 always fails.
        double draw = Random.Shared.NextDouble();
        bool unavailable = draw < settings.TransientFailureRate;
        if (unavailable)
        {
            throw new PaymentProviderUnavailableException(
                "The payment provider is unavailable (simulated).");
        }

        // One step, and not "look, then add": two charges with the same key
        // at the same time get the same answer.
        ChargeResult decided = Decide(settings, amount);
        ChargeResult answer = _answers.GetOrAdd(idempotencyKey, decided);
        return answer;
    }

    private static ChargeResult Decide(
        SimulationSettings settings,
        decimal amount)
    {
        bool aboveLimit = amount > settings.DeclineAbove;
        if (aboveLimit)
        {
            decimal limit = settings.DeclineAbove!.Value;
            string reason = DeclineReason(amount, limit);
            ChargeResult rejected = ChargeResult.Rejected(reason);
            return rejected;
        }

        ChargeResult approved = ChargeResult.Approved;
        return approved;
    }

    private static string DeclineReason(decimal amount, decimal limit)
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        string amountText = amount.ToString("0.00", invariant);
        string limitText = limit.ToString("0.00", invariant);
        string reason =
            $"The amount {amountText} is above the limit of {limitText}.";
        return reason;
    }
}

/// <summary>The provider's answer to a charge.</summary>
/// <param name="IsApproved">True when the money was taken.</param>
/// <param name="Reason">Why it was rejected; null when approved.</param>
internal sealed record ChargeResult(bool IsApproved, string? Reason)
{
    public static ChargeResult Approved { get; } = new(true, null);

    public static ChargeResult Rejected(string reason)
    {
        ChargeResult result = new(false, reason);
        return result;
    }
}

/// <summary>
///     The provider could not answer. Not a rejection: the same charge may
///     succeed later.
/// </summary>
/// <remarks>
///     What happens to the message: like any exception other than a poison
///     message, the consumer host sends it to a retry queue (5 s, 30 s,
///     2 min) and, after the last attempt, to the dead-letter queue.
/// </remarks>
internal sealed class PaymentProviderUnavailableException(string message)
    : Exception(message);
