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

    /// <summary>
    ///     Changed only by the <c>UnitOfWork</c>, which adds to it or
    ///     subtracts from it directly in the database.
    /// </summary>
    public int StockQuantity { get; set; }
}
