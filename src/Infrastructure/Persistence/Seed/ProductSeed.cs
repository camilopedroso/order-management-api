using OrderManagement.Infrastructure.Persistence.DataModels;

namespace OrderManagement.Infrastructure.Persistence.Seed;

/// <summary>
///     The products the database is created with.
/// </summary>
/// <remarks>
///     Why: the assessment asks for no endpoint to add products, so without
///     them no order could ever be placed.
///     Why PROD-001 and PROD-002 cost 50.00: they are the products of the
///     assessment's example, so its request returns its exact response
///     (a total of 150.00).
///     How they get to the database: through a migration (HasData in
///     <c>ProductConfiguration</c>), so the same command that creates the
///     tables creates the products.
///     When the stock runs out during tests: <c>scripts/restock.sql</c>
///     adds units without recreating the database.
/// </remarks>
internal static class ProductSeed
{
    public const int InitialStock = 100;

    public static IReadOnlyList<ProductDataModel> Products()
    {
        List<ProductDataModel> products =
        [
            Product("PROD-001", "Wireless Mouse", 50.00m),
            Product("PROD-002", "USB-C Keyboard", 50.00m),
            Product("PROD-003", "27-inch Monitor", 1299.90m),
            Product("PROD-004", "Laptop Stand", 89.90m),
            Product("PROD-005", "Noise-Cancelling Headphones", 349.00m)
        ];

        return products;
    }

    private static ProductDataModel Product(
        string id,
        string name,
        decimal price)
    {
        ProductDataModel product = new()
        {
            Id = id,
            Name = name,
            Price = price,
            StockQuantity = InitialStock
        };

        return product;
    }
}
