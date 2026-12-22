namespace OrderManagement.Domain.OrderAggregate;

/// <summary>
///     One line of an order: which product, how many units, and the price of
///     each unit when the order was placed. A value object: it has no
///     identity of its own and never changes after the order is created.
/// </summary>
/// <remarks>
///     Why the unit price is copied from the product: the order keeps the
///     price it was placed with, even if the catalog price changes later.
/// </remarks>
public sealed record OrderItem
{
    private OrderItem(string productId, int quantity, decimal unitPrice)
    {
        ProductId = productId;
        Quantity = quantity;
        UnitPrice = unitPrice;
        Subtotal = unitPrice * quantity;
    }

    public string ProductId { get; }
    public int Quantity { get; }
    public decimal UnitPrice { get; }

    /// <summary>
    ///     <see cref="UnitPrice"/> × <see cref="Quantity"/>. Exact, with no
    ///     rounding: the price has two decimal places and the quantity is a
    ///     whole number.
    /// </summary>
    public decimal Subtotal { get; }

    /// <summary>
    ///     Used by <see cref="Order.Place"/>, which has already checked the
    ///     quantity and the product.
    /// </summary>
    internal static OrderItem Create(
        string productId,
        int quantity,
        decimal unitPrice)
    {
        OrderItem orderItem = new(productId, quantity, unitPrice);
        return orderItem;
    }

    /// <summary>
    ///     Rebuilds an item that already exists, from what was stored.
    /// </summary>
    /// <remarks>
    ///     Where it is used: by the Infrastructure, when a repository or a
    ///     query loads an order.
    /// </remarks>
    /// <exception cref="ArgumentException">
    ///     A blank product id, a quantity that is not positive or a negative
    ///     price: a bug of the caller, since only valid items are stored.
    /// </exception>
    public static OrderItem Restore(
        string productId,
        int quantity,
        decimal unitPrice)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        ArgumentOutOfRangeException.ThrowIfNegative(unitPrice);

        OrderItem orderItem = new(productId, quantity, unitPrice);
        return orderItem;
    }
}
