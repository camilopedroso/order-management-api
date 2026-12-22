using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Domain.Common.DomainErrors;

public static partial class Errors
{
    public static class Orders
    {
        public static Error NotFound
        {
            get
            {
                Error error = Error.NotFound(
                    "Order.NotFound", "The order does not exist.");

                return error;
            }
        }

        public static Error InvalidCustomerId
        {
            get
            {
                string description =
                    "The customer id is required and must have at most "
                    + $"{Order.CustomerIdMaxLength} characters.";
                Error error = Error.Validation(
                    "Order.InvalidCustomerId",
                    description,
                    nameof(Order.CustomerId));

                return error;
            }
        }

        public static Error NoItems
        {
            get
            {
                Error error = Error.Validation(
                    "Order.NoItems",
                    "An order must contain at least one item.",
                    nameof(Order.Items));

                return error;
            }
        }

        /// <param name="field">Input field, e.g. Items[0].ProductId.</param>
        public static Error MissingProductId(string field)
        {
            Error error = Error.Validation(
                "Order.MissingProductId",
                "Each item needs a product id.",
                field);

            return error;
        }

        /// <param name="field">Input field, e.g. Items[0].Quantity.</param>
        public static Error InvalidQuantity(string field)
        {
            Error error = Error.Validation(
                "Order.InvalidQuantity",
                "The quantity must be greater than zero.",
                field);

            return error;
        }

        public static Error CannotBeCancelled(OrderStatus status)
        {
            Error error = Error.Conflict(
                "Order.CannotBeCancelled",
                $"An order in status '{status}' cannot be cancelled.");

            return error;
        }

        public static Error CannotBeConfirmed(OrderStatus status)
        {
            Error error = Error.Conflict(
                "Order.CannotBeConfirmed",
                $"An order in status '{status}' cannot be confirmed.");

            return error;
        }

        public static Error CannotRejectPayment(OrderStatus status)
        {
            Error error = Error.Conflict(
                "Order.CannotRejectPayment",
                $"The payment of an order in status '{status}' cannot be "
                + "rejected.");

            return error;
        }

        public static Error CannotExpirePayment(OrderStatus status)
        {
            Error error = Error.Conflict(
                "Order.CannotExpirePayment",
                $"The payment of an order in status '{status}' cannot "
                + "expire.");

            return error;
        }

        public static Error CannotBeShipped(OrderStatus status)
        {
            Error error = Error.Conflict(
                "Order.CannotBeShipped",
                $"An order in status '{status}' cannot be shipped.");

            return error;
        }
    }
}
