namespace OrderManagement.Infrastructure.Persistence.DataModels;

/// <summary>
///     A row of <c>[Sales].[OrderItems]</c>: one line of an order.
/// </summary>
internal sealed class OrderItemDataModel
{
    public long OrderId { get; set; }

    /// <summary>
    ///     The line's position in the order, from 1.
    /// </summary>
    /// <remarks>
    ///     Why: without it, the database returns the lines in any order, and
    ///     a retry of the request could show the items in an order different
    ///     from the first answer.
    /// </remarks>
    public int LineNumber { get; set; }

    public string ProductId { get; set; } = string.Empty;

    public int Quantity { get; set; }

    /// <summary>
    ///     The price when the order was placed, not today's price.
    /// </summary>
    public decimal UnitPrice { get; set; }
}
