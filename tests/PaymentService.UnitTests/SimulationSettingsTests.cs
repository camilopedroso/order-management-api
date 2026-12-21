using FluentAssertions;
using OrderManagement.PaymentService.Simulation;

namespace OrderManagement.PaymentService.UnitTests;

public sealed class SimulationSettingsTests
{
    [Theory]
    [InlineData(null, 0.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(1000.0, 0.5)]
    [InlineData(1000.0, 1.0)]
    public void Valid_settings_have_no_errors(
        double? declineAbove,
        double rate)
    {
        // Arrange: InlineData cannot hold a decimal.
        decimal? limit = (decimal?)declineAbove;
        SimulationSettings settings = new(limit, rate);

        // Act
        Dictionary<string, string[]> errors = settings.Validate();

        // Assert
        errors.Should().BeEmpty();
    }

    [Fact]
    public void A_negative_limit_is_refused()
    {
        SimulationSettings settings = new(-0.01m, 0.0);

        Dictionary<string, string[]> errors = settings.Validate();

        errors.Should().ContainKey("declineAbove");
        errors.Should().HaveCount(1);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public void A_rate_outside_zero_to_one_is_refused(double rate)
    {
        SimulationSettings settings = new(null, rate);

        Dictionary<string, string[]> errors = settings.Validate();

        errors.Should().ContainKey("transientFailureRate");
        errors.Should().HaveCount(1);
    }
}
