using FluentValidation;
using OrderManagement.Application.Common.Idempotency;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Application.Orders.Commands.PlaceOrder;

/// <summary>
///     Checks the shape of the request before it reaches the domain. Every
///     rule reuses the code and the message of the matching domain error,
///     so a failure looks the same whichever layer caught it.
/// </summary>
/// <remarks>
///     Run by the <c>ValidationDecorator</c> before the
///     <see cref="PlaceOrderCommandHandler"/>. The fields of the items come
///     out as <c>Items[0].Quantity</c>, the same names the domain uses.
///     Every rule sets <c>WithErrorCode</c> and <c>WithMessage</c>;
///     otherwise FluentValidation's default codes would reach the client.
/// </remarks>
public sealed class PlaceOrderCommandValidator
    : AbstractValidator<PlaceOrderCommand>
{
    public PlaceOrderCommandValidator()
    {
        // One error per field: stop at the first rule that fails.
        RuleLevelCascadeMode = CascadeMode.Stop;

        Error invalidKey = IdempotencyErrors.InvalidKey;
        RuleFor(command => command.IdempotencyKey)
            .NotEmpty()
            .WithErrorCode(invalidKey.Code).WithMessage(invalidKey.Description)
            .MaximumLength(IdempotencyKey.MaxLength)
            .WithErrorCode(invalidKey.Code).WithMessage(invalidKey.Description)
            .OverridePropertyName(invalidKey.Field);

        Error invalidCustomer = Errors.Orders.InvalidCustomerId;
        RuleFor(command => command.CustomerId)
            .NotEmpty()
            .WithErrorCode(invalidCustomer.Code)
            .WithMessage(invalidCustomer.Description)
            .MaximumLength(Order.CustomerIdMaxLength)
            .WithErrorCode(invalidCustomer.Code)
            .WithMessage(invalidCustomer.Description);

        Error noItems = Errors.Orders.NoItems;
        Error tooManyItems = PlaceOrderErrors.TooManyItems;
        RuleFor(command => command.Items)
            .NotEmpty()
            .WithErrorCode(noItems.Code).WithMessage(noItems.Description)
            .Must(orderItems => orderItems.Count <= PlaceOrderCommand.MaxItems)
            .WithErrorCode(tooManyItems.Code)
            .WithMessage(tooManyItems.Description);

        // Continue: with the class's Stop, the first item with an error
        // would hide the errors of all the others. Each item still stops
        // at its own first error (ItemRules).
        RuleForEach(command => command.Items)
            .Cascade(CascadeMode.Continue)
            .ChildRules(ItemRules);
    }

    private static void ItemRules(InlineValidator<PlaceOrderItem> item)
    {
        item.RuleLevelCascadeMode = CascadeMode.Stop;

        // The field is irrelevant here: only the code and the message are
        // reused; FluentValidation names the field (Items[0].ProductId).
        Error missingProduct = Errors.Orders.MissingProductId(string.Empty);
        Error invalidProduct = Errors.Products.InvalidId;
        item.RuleFor(orderLine => orderLine.ProductId)
            .NotEmpty()
            .WithErrorCode(missingProduct.Code)
            .WithMessage(missingProduct.Description)
            .MaximumLength(Product.IdMaxLength)
            .WithErrorCode(invalidProduct.Code)
            .WithMessage(invalidProduct.Description);

        Error invalidQuantity = Errors.Orders.InvalidQuantity(string.Empty);
        Error quantityTooLarge = PlaceOrderErrors.QuantityTooLarge;
        item.RuleFor(orderLine => orderLine.Quantity)
            .GreaterThan(0)
            .WithErrorCode(invalidQuantity.Code)
            .WithMessage(invalidQuantity.Description)
            .LessThanOrEqualTo(PlaceOrderCommand.MaxQuantityPerItem)
            .WithErrorCode(quantityTooLarge.Code)
            .WithMessage(quantityTooLarge.Description);
    }
}
