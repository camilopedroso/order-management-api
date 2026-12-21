namespace OrderManagement.Infrastructure.Persistence.DataModels;

/// <summary>
///     A row of <c>[Sales].[Orders]</c>: the shape in which an <c>Order</c>
///     is stored.
/// </summary>
/// <remarks>
///     Why a data model, and not the aggregate itself: the aggregate is the
///     business model, and this class is the database model. Kept apart,
///     each one changes without dragging the other along: the idempotency
///     key and the row version live here, and the domain never hears of
///     them.
///     Where it is built: in the <see cref="DataModelMapper"/>, from the
///     aggregate, and back.
/// </remarks>
internal sealed class OrderDataModel
{
    /// <summary>
    ///     The number from the <c>[Sales].[OrderNumbers]</c> sequence
    ///     (10001); the "ORD-" prefix is added only at the edges.
    /// </summary>
    public long Id { get; set; }

    public string CustomerId { get; set; } = string.Empty;

    /// <summary>
    ///     The status's name (Pending, Confirmed...), not a number.
    /// </summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>
    ///     A copy of the sum of the items, so a page of orders is read
    ///     without adding up the items of each one.
    /// </summary>
    public decimal TotalAmount { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The client's <c>Idempotency-Key</c> header.</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    ///     The SHA-256 of the request, to tell a retry (same request) from a
    ///     reused key (another request).
    /// </summary>
    public string RequestHash { get; set; } = string.Empty;

    /// <summary>
    ///     Changed by SQL Server on every update; see the remarks of
    ///     <see cref="ProductDataModel.RowVersion"/>.
    /// </summary>
    public byte[] RowVersion { get; set; } = [];

    public List<OrderItemDataModel> Items { get; set; } = [];
}
