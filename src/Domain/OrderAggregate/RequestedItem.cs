namespace OrderManagement.Domain.OrderAggregate;

/// <summary>
///     One item as the customer asked for it: a product id and a quantity,
///     not yet checked. <see cref="Order.Place"/> checks it and turns it into
///     an <see cref="OrderItem"/>, with the product's price.
/// </summary>
public sealed record RequestedItem(string ProductId, int Quantity);
