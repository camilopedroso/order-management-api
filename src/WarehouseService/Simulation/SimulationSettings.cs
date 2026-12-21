namespace OrderManagement.WarehouseService.Simulation;

/// <summary>
///     How the simulated warehouse behaves, from the <c>Simulation</c>
///     section of the appsettings.
/// </summary>
/// <param name="PreparationTime">
///     How long the goods of a confirmed order take to be picked and
///     packed before they leave. While the order is being prepared, a
///     cancel still stops the shipment.
/// </param>
internal sealed record SimulationSettings(TimeSpan PreparationTime)
{
    public const string SectionName = "Simulation";

    /// <summary>A day is more than any demonstration needs.</summary>
    public static readonly TimeSpan MaxPreparationTime = TimeSpan.FromDays(1);

    /// <summary>The value when the section is missing.</summary>
    public static SimulationSettings Default { get; } =
        new(TimeSpan.FromSeconds(15));

    /// <summary>The errors found; empty when the settings are valid.</summary>
    public List<string> Validate()
    {
        List<string> errors = [];

        bool inRange = PreparationTime >= TimeSpan.Zero
            && PreparationTime <= MaxPreparationTime;
        if (!inRange)
        {
            errors.Add(
                $"PreparationTime must be between 00:00:00 and "
                    + $"{MaxPreparationTime} (it was {PreparationTime}).");
        }

        return errors;
    }
}
