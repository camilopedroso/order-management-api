using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Orders.Commands.PlaceOrder;

/// <summary>
///     The limits a request must respect, on top of the domain's rules.
/// </summary>
/// <remarks>
///     Why here and not in the domain: they protect the API (the size of a
///     request), not a business invariant.
/// </remarks>
public static class PlaceOrderErrors
{
    public static Error TooManyItems
    {
        get
        {
            Error error = Error.Validation(
                "Order.TooManyItems",
                "An order may have at most "
                + $"{PlaceOrderCommand.MaxItems} items.",
                "Items");

            return error;
        }
    }

    public static Error QuantityTooLarge
    {
        get
        {
            Error error = Error.Validation(
                "Order.QuantityTooLarge",
                "The quantity of an item may be at most "
                + $"{PlaceOrderCommand.MaxQuantityPerItem}.");

            return error;
        }
    }
}
