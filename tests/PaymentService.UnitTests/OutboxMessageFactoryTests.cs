using System.Text.Json;
using FluentAssertions;
using OrderManagement.PaymentService.Outbox;
using OrderManagement.PaymentService.Payments;

namespace OrderManagement.PaymentService.UnitTests;

/// <summary>
///     The answers as the orders service reads them: these JSON shapes are
///     the contract between the two services.
/// </summary>
public sealed class OutboxMessageFactoryTests
{
    private static readonly DateTime ProcessedAt =
        new(2026, 11, 27, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void An_approved_payment_becomes_PaymentApproved()
    {
        // Arrange
        Payment payment = CreatePayment(PaymentStatus.Approved, reason: null);

        // Act
        OutboxMessage row = OutboxMessageFactory.Create(payment);

        // Assert
        row.Type.Should().Be("PaymentApproved");
        row.OrderId.Should().Be("ORD-10001");
        row.OccurredAt.Should().Be(ProcessedAt);
        row.ProcessedAt.Should().BeNull();
        row.Content.Should().Be("""{"orderId":"ORD-10001"}""");
    }

    [Fact]
    public void A_rejected_payment_becomes_PaymentRejected_with_the_reason()
    {
        // Arrange
        Payment payment =
            CreatePayment(PaymentStatus.Rejected, "Above the limit.");

        // Act
        OutboxMessage row = OutboxMessageFactory.Create(payment);

        // Assert
        row.Type.Should().Be("PaymentRejected");
        using JsonDocument json = JsonDocument.Parse(row.Content);
        json.RootElement.GetProperty("orderId").GetString()
            .Should().Be("ORD-10001");
        json.RootElement.GetProperty("reason").GetString()
            .Should().Be("Above the limit.");
    }

    private static Payment CreatePayment(
        PaymentStatus status,
        string? reason)
    {
        Payment payment = new()
        {
            OrderId = "ORD-10001",
            CustomerId = "CUST-1001",
            Amount = 150.00m,
            Status = status,
            Reason = reason,
            ProcessedAt = ProcessedAt
        };

        return payment;
    }
}
