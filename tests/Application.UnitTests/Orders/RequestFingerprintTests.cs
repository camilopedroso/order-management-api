using FluentAssertions;
using OrderManagement.Application.Orders.Commands.PlaceOrder;

namespace OrderManagement.Application.UnitTests.Orders;

public class RequestFingerprintTests
{
    [Fact]
    [Trait("Category", "Idempotency")]
    public void The_Same_Order_Written_Differently_Should_Match()
    {
        // Arrange: spaces around the customer, product ids in lower case,
        // and another key.
        PlaceOrderCommand original = TestData.PlaceOrderCommand();
        PlaceOrderCommand retry = new(
            "another-key",
            " CUST-1001 ",
            [new("prod-001", 2), new(" PROD-002", 1)]);

        // Act
        string originalHash = RequestFingerprint.Compute(original);
        string retryHash = RequestFingerprint.Compute(retry);

        // Assert
        retryHash.Should().Be(originalHash);
        originalHash.Should().HaveLength(64);
    }

    [Theory]
    [Trait("Category", "Idempotency")]
    [InlineData("CUST-1002", "PROD-001", 2)]
    [InlineData("CUST-1001", "PROD-003", 2)]
    [InlineData("CUST-1001", "PROD-001", 3)]
    public void A_Different_Order_Should_Not_Match(
        string customerId,
        string productId,
        int quantity)
    {
        // Arrange
        PlaceOrderCommand original = TestData.PlaceOrderCommand();
        PlaceOrderCommand other = new(
            TestData.IdempotencyKey,
            customerId,
            [new(productId, quantity), new("PROD-002", 1)]);

        // Act
        string originalHash = RequestFingerprint.Compute(original);
        string otherHash = RequestFingerprint.Compute(other);

        // Assert
        otherHash.Should().NotBe(originalHash);
    }

    [Fact]
    [Trait("Category", "Idempotency")]
    public void Separators_Inside_The_Values_Should_Not_Collide()
    {
        // Arrange: the same characters, split differently between the
        // product id and the next item.
        PlaceOrderCommand first = new(
            TestData.IdempotencyKey,
            TestData.CustomerId,
            [new("A\",\"B", 1)]);
        PlaceOrderCommand second = new(
            TestData.IdempotencyKey,
            TestData.CustomerId,
            [new("A", 1), new("B", 1)]);

        // Act
        string firstHash = RequestFingerprint.Compute(first);
        string secondHash = RequestFingerprint.Compute(second);

        // Assert
        firstHash.Should().NotBe(secondHash);
    }
}
