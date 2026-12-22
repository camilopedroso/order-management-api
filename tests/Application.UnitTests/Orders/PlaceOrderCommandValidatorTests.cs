using FluentAssertions;
using FluentValidation.Results;
using OrderManagement.Application.Common.Idempotency;
using OrderManagement.Application.Orders.Commands.PlaceOrder;
using OrderManagement.Domain.Common.DomainErrors;

namespace OrderManagement.Application.UnitTests.Orders;

public class PlaceOrderCommandValidatorTests
{
    private readonly PlaceOrderCommandValidator _validator = new();

    [Fact]
    [Trait("Category", "Validator")]
    public void A_Valid_Request_Should_Pass()
    {
        // Act
        ValidationResult result =
            _validator.Validate(TestData.PlaceOrderCommand());

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Fact]
    [Trait("Category", "Validator")]
    public void A_Missing_Idempotency_Key_Should_Fail_On_The_Header()
    {
        // Arrange
        PlaceOrderCommand command =
            TestData.PlaceOrderCommand() with { IdempotencyKey = " " };

        // Act
        ValidationResult result = _validator.Validate(command);

        // Assert
        ValidationFailure failure = result.Errors.Should().ContainSingle()
            .Which;
        failure.ErrorCode.Should().Be(IdempotencyErrors.InvalidKey.Code);
        failure.PropertyName.Should().Be("Idempotency-Key");
    }

    [Fact]
    [Trait("Category", "Validator")]
    public void Item_Errors_Should_Use_The_Domain_Codes_And_Fields()
    {
        // Arrange
        List<PlaceOrderItem> orderItems =
        [
            new("", 1),
            new("PROD-002", 0),
            new("PROD-003", PlaceOrderCommand.MaxQuantityPerItem + 1)
        ];
        PlaceOrderCommand command =
            TestData.PlaceOrderCommand() with { Items = orderItems };

        // Act
        ValidationResult result = _validator.Validate(command);

        // Assert
        List<(string Field, string Code)> failures =
        [
            .. result.Errors.Select(
                failure => (failure.PropertyName, failure.ErrorCode))
        ];
        failures.Should().BeEquivalentTo(
        [
            ("Items[0].ProductId", Errors.Orders.MissingProductId("").Code),
            ("Items[1].Quantity", Errors.Orders.InvalidQuantity("").Code),
            ("Items[2].Quantity", PlaceOrderErrors.QuantityTooLarge.Code)
        ]);
    }

    [Fact]
    [Trait("Category", "Validator")]
    public void An_Order_Without_Items_Should_Fail()
    {
        // Arrange
        PlaceOrderCommand command =
            TestData.PlaceOrderCommand() with { Items = [] };

        // Act
        ValidationResult result = _validator.Validate(command);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.ErrorCode.Should().Be(Errors.Orders.NoItems.Code);
    }

    [Fact]
    [Trait("Category", "Validator")]
    public void An_Order_With_Too_Many_Items_Should_Fail()
    {
        // Arrange
        List<PlaceOrderItem> orderItems =
        [
            .. Enumerable.Range(1, PlaceOrderCommand.MaxItems + 1)
                .Select(number => new PlaceOrderItem($"PROD-{number}", 1))
        ];
        PlaceOrderCommand command =
            TestData.PlaceOrderCommand() with { Items = orderItems };

        // Act
        ValidationResult result = _validator.Validate(command);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.ErrorCode.Should().Be(PlaceOrderErrors.TooManyItems.Code);
    }
}
