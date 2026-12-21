namespace OrderManagement.Infrastructure.Persistence.DataModels;

/// <summary>A row of <c>[Catalog].[Products]</c>.</summary>
internal sealed class ProductDataModel
{
    /// <summary>
    ///     Stored in upper case (PROD-001), as the domain creates it.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public decimal Price { get; set; }

    public int StockQuantity { get; set; }

    /// <summary>
    ///     A number SQL Server changes on every update of the row
    ///     (<c>rowversion</c>).
    /// </summary>
    /// <remarks>
    ///     Why: optimistic concurrency. EF Core adds
    ///     <c>WHERE RowVersion = @read</c> to the update; if another request
    ///     changed the row after it was read, no row matches, and EF throws
    ///     instead of overwriting the other change.
    ///     Example: two orders read 1 unit in stock and both reserve it; the
    ///     second update finds a new row version and fails, so the stock
    ///     never goes below zero.
    ///     Where it is caught: in the <c>UnitOfWork</c>, which turns it into
    ///     a <c>ConcurrencyConflictException</c>.
    /// </remarks>
    public byte[] RowVersion { get; set; } = [];
}
