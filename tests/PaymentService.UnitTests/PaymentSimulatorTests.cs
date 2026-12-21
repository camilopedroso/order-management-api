using FluentAssertions;
using Microsoft.Extensions.Logging.Testing;
using OrderManagement.PaymentService.Simulation;

namespace OrderManagement.PaymentService.UnitTests;

public sealed class PaymentSimulatorTests
{
    [Fact]
    public void Without_a_limit_every_amount_is_approved()
    {
        PaymentSimulator simulator = Create(SimulationSettings.ApproveAll);

        ChargeResult result = simulator.Charge(1_000_000.00m);

        result.IsApproved.Should().BeTrue();
        result.Reason.Should().BeNull();
    }

    [Fact]
    public void An_amount_equal_to_the_limit_is_approved()
    {
        PaymentSimulator simulator = Create(new(1000.00m, 0.0));

        ChargeResult result = simulator.Charge(1000.00m);

        result.IsApproved.Should().BeTrue();
    }

    [Fact]
    public void An_amount_above_the_limit_is_rejected_with_the_reason()
    {
        PaymentSimulator simulator = Create(new(1000.00m, 0.0));

        ChargeResult result = simulator.Charge(1299.90m);

        result.IsApproved.Should().BeFalse();
        result.Reason.Should().Be(
            "The amount 1299.90 is above the limit of 1000.00.");
    }

    [Fact]
    public void A_rate_of_one_always_fails_as_unavailable()
    {
        PaymentSimulator simulator = Create(new(null, 1.0));

        Action charge = () => simulator.Charge(50.00m);

        charge.Should().Throw<PaymentProviderUnavailableException>();
    }

    [Fact]
    public void A_failure_comes_before_the_limit()
    {
        // The provider is down: it cannot reject anything either.
        PaymentSimulator simulator = Create(new(0.00m, 1.0));

        Action charge = () => simulator.Charge(50.00m);

        charge.Should().Throw<PaymentProviderUnavailableException>();
    }

    [Fact]
    public void A_change_applies_to_the_next_charge()
    {
        // Arrange
        PaymentSimulator simulator = Create(SimulationSettings.ApproveAll);
        SimulationSettings declineAll = new(0.00m, 0.0);

        // Act
        simulator.Change(declineAll);
        ChargeResult result = simulator.Charge(50.00m);

        // Assert
        simulator.Settings.Should().Be(declineAll);
        result.IsApproved.Should().BeFalse();
    }

    private static PaymentSimulator Create(SimulationSettings settings)
    {
        FakeLogger<PaymentSimulator> logger = new();
        PaymentSimulator simulator = new(settings, logger);
        return simulator;
    }
}
