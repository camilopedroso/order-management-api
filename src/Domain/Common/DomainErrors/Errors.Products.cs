using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Domain.Common.DomainErrors;

public static partial class Errors
{
    public static class Products
    {
        public static Error InvalidId
        {
            get
            {
                string description =
                    "The product id is required and must have at most "
                    + $"{Product.IdMaxLength} characters.";
                Error error = Error.Validation(
                    "Product.InvalidId", description, nameof(Product.Id));

                return error;
            }
        }

        public static Error InvalidName
        {
            get
            {
                string description =
                    "The product name is required and must have at most "
                    + $"{Product.NameMaxLength} characters.";
                Error error = Error.Validation(
                    "Product.InvalidName", description, nameof(Product.Name));

                return error;
            }
        }

        public static Error InvalidPrice
        {
            get
            {
                Error error = Error.Validation(
                    "Product.InvalidPrice",
                    "The price must be greater than zero, with at most "
                    + $"{Product.PriceDecimals} decimal places.",
                    nameof(Product.Price));

                return error;
            }
        }

        public static Error InvalidStock
        {
            get
            {
                Error error = Error.Validation(
                    "Product.InvalidStock",
                    "The stock quantity cannot be negative.",
                    nameof(Product.StockQuantity));

                return error;
            }
        }

        /// <summary>
        ///     An order asked for a product that does not exist. Validation
        ///     (400), not NotFound (404): the URL exists; the request body is
        ///     what is wrong.
        /// </summary>
        /// <param name="productId">The id, as the client sent it.</param>
        /// <param name="field">Input field, e.g. Items[0].ProductId.</param>
        public static Error NotFound(string productId, string field)
        {
            Error error = Error.Validation(
                "Product.NotFound",
                $"Product '{productId}' does not exist.",
                field);

            return error;
        }

        /// <summary>
        ///     The product exists, but not with enough units for the order.
        ///     Conflict (409): the request is valid, but the current stock
        ///     prevents it, and it may succeed later.
        /// </summary>
        /// <remarks>
        ///     The available quantity is not in the message: a client does not
        ///     need it to fix the order, and it would expose the stock level.
        /// </remarks>
        public static Error InsufficientStock(string productId)
        {
            Error error = Error.Conflict(
                "Product.InsufficientStock",
                $"There is not enough stock of product '{productId}'.");

            return error;
        }
    }
}
