using FluentAssertions;
using OrderManagement.WarehouseService.Simulation;

namespace OrderManagement.WarehouseService.UnitTests;

public sealed class SimulationSettingsTests
{
    [Theory]
    [InlineData("00:00:00")]
    [InlineData("00:00:15")]
    [InlineData("1.00:00:00")]
    public void A_time_from_zero_to_a_day_is_valid(string time)
    {
        TimeSpan preparationTime = TimeSpan.Parse(time);
        SimulationSettings settings = new(preparationTime);

        List<string> errors = settings.Validate();

        errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("-00:00:01")]
    [InlineData("1.00:00:01")]
    public void A_time_outside_zero_to_a_day_is_refused(string time)
    {
        TimeSpan preparationTime = TimeSpan.Parse(time);
        SimulationSettings settings = new(preparationTime);

        List<string> errors = settings.Validate();

        errors.Should().ContainSingle()
            .Which.Should().StartWith("PreparationTime must be between");
    }
}
