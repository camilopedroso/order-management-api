using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Models;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Domain.ProductAggregate;

/// <summary>
///     A product of the catalog, with its current price and the units in
///     stock. It is an aggregate of its own: orders refer to it by id and
///     copy its price, so a later price change does not alter past orders.
/// </summary>
/// <remarks>
///     The stock only changes through an order (<c>Order.Place</c> reserves
///     it, <c>Order.Cancel</c> gives it back), which is why
///     <see cref="Reserve"/> and <see cref="Release"/> are internal. When two
///     orders reserve the same product at the same time, the database decides
///     (it subtracts from the current stock, in the Infrastructure); the
///     domain only keeps each change valid.
///     Product ids ignore case: prod-001 and PROD-001 are the same product.
///     The id is stored in upper case, so that two products are equal by
///     their id as written; lookups by a client's id ignore case (see
///     <c>Order.Place</c>), as does SQL Server's default collation.
/// </remarks>
public sealed class Product : AggregateRoot<string>
{
    public const int IdMaxLength = 50;
    public const int NameMaxLength = 200;

    /// <summary>
    ///     Prices are in a single currency, with cents: they are stored as
    ///     decimal(18,2).
    /// </summary>
    public const int PriceDecimals = 2;

    private Product(string id, string name, decimal price, int stockQuantity)
        : base(id)
    {
        Name = name;
        Price = price;
        StockQuantity = stockQuantity;
    }

    public string Name { get; private set; }
    public decimal Price { get; private set; }
    public int StockQuantity { get; private set; }

    /// <summary>
    /// *factory*
    ///     Creates a product, checking every rule at once.
    /// </summary>
    /// <remarks>
    ///     Where it is used: there is no endpoint to manage the catalog (it is
    ///     out of the assessment's scope), so today only the seed data and
    ///     the tests create products.
    /// </remarks>
    /// <returns>
    ///     The product, or all the rules that failed (not only the first).
    /// </returns>
    public static Result<Product> Create(
        string id,
        string name,
        decimal price,
        int stockQuantity)
    {
        List<Error> errors = [];

        if (string.IsNullOrWhiteSpace(id) || id.Length > IdMaxLength)
        {
            errors.Add(Errors.Products.InvalidId);
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > NameMaxLength)
        {
            errors.Add(Errors.Products.InvalidName);
        }

        decimal roundedPrice = decimal.Round(price, PriceDecimals);

        if (price <= 0 || roundedPrice != price)
        {
            errors.Add(Errors.Products.InvalidPrice);
        }

        if (stockQuantity < 0)
        {
            errors.Add(Errors.Products.InvalidStock);
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        string upperId = id.ToUpperInvariant();
        string trimmedName = name.Trim();
        Product product = new(upperId, trimmedName, price, stockQuantity);

        return product;
    }

    /// <summary>
    ///     Rebuilds a product that already exists, from what was stored.
    /// </summary>
    /// <remarks>
    ///     Why it differs from <see cref="Create"/>: the values were valid
    ///     when they were saved, so they are not checked again as input; a
    ///     blank id or name is a bug of the caller and throws.
    ///     Where it is used: by the Infrastructure, when a repository loads a
    ///     product.
    /// </remarks>
    /// <exception cref="ArgumentException">
    ///     <paramref name="id"/> or <paramref name="name"/> is blank.
    /// </exception>
    public static Product Restore(
        string id,
        string name,
        decimal price,
        int stockQuantity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Product product = new(id, name, price, stockQuantity);
        return product;
    }

    /// <summary>
    ///     True when there are at least <paramref name="quantity"/> units in
    ///     stock.
    /// </summary>
    public bool HasStockFor(int quantity)
    {
        bool hasStock = quantity <= StockQuantity;
        return hasStock;
    }

    /// <summary>
    ///     Takes <paramref name="quantity"/> units out of the stock for an
    ///     order.
    /// </summary>
    /// <remarks>
    ///     Why it throws instead of returning an error: <c>Order.Place</c>
    ///     checks every item with <see cref="HasStockFor"/> before reserving
    ///     anything, so reaching here without stock is a bug, not an input.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="quantity"/> is not positive or exceeds the stock.
    /// </exception>
    internal void Reserve(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(
            quantity, StockQuantity);

        StockQuantity -= quantity;
    }

    /// <summary>
    ///     Gives back <paramref name="quantity"/> units reserved by an order
    ///     that was cancelled.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="quantity"/> is not positive.
    /// </exception>
    internal void Release(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        StockQuantity += quantity;
    }
}
