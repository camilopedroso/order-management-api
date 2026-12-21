using FluentAssertions;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Domain.UnitTests.Orders;

public class OrderIdTests
{
    [Fact]
    [Trait("Category", "Domain")]
    public void ToString_Should_Write_The_Id_As_In_The_Assessment()
    {
        // Arrange
        OrderId id = OrderId.FromNumber(10001);

        // Act
        string text = id.ToString();

        // Assert
        text.Should().Be("ORD-10001");
    }

    [Theory]
    [Trait("Category", "Domain")]
    [InlineData("ORD-10001")]
    [InlineData("ord-10001")]
    public void TryParse_Should_Read_An_Id_Ignoring_The_Case_Of_The_Prefix(
        string text)
    {
        // Act
        bool parsed = OrderId.TryParse(text, out OrderId? id);

        // Assert
        parsed.Should().BeTrue();
        id.Should().Be(OrderId.FromNumber(10001));
    }

    [Theory]
    [Trait("Category", "Domain")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("10001")]
    [InlineData("ORD-")]
    [InlineData("ORD-0")]
    [InlineData("ORD-010001")]
    [InlineData("ORD-+10001")]
    [InlineData("ORD- 10001")]
    [InlineData("ORD-10001x")]
    [InlineData("ORD-99999999999999999999")]
    [InlineData("INV-10001")]
    public void TryParse_Should_Refuse_Anything_That_Is_Not_An_Id(
        string? text)
    {
        // Act
        bool parsed = OrderId.TryParse(text, out OrderId? id);

        // Assert
        parsed.Should().BeFalse();
        id.Should().BeNull();
    }

    [Theory]
    [Trait("Category", "Domain")]
    [InlineData(0)]
    [InlineData(-1)]
    public void FromNumber_Should_Refuse_A_Number_That_Is_Not_Positive(
        long number)
    {
        // Act
        Func<OrderId> act = () => OrderId.FromNumber(number);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
