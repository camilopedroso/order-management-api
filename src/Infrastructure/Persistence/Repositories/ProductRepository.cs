using Microsoft.EntityFrameworkCore;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Domain.ProductAggregate;
using OrderManagement.Infrastructure.Persistence.DataModels;

namespace OrderManagement.Infrastructure.Persistence.Repositories;

/// <summary>
///     Loads the products an order needs and registers them, so that the
///     reserved or released stock is saved with the order.
/// </summary>
internal sealed class ProductRepository(
    OrderManagementDbContext context,
    DomainObjectTracker tracker) : IProductRepository
{
    public async Task<IReadOnlyList<Product>> GetByIdsAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken cancellationToken)
    {
        List<string> wantedIds = [.. ids.Select(Normalize).Distinct()];

        // Identity map, as in OrderRepository: a product already loaded in
        // this request is reused, so its stock is counted once.
        List<Product> products = [];
        List<string> missingIds = [];
        foreach (string id in wantedIds)
        {
            Product? alreadyLoaded = tracker.FindProduct(id);
            if (alreadyLoaded is not null)
            {
                products.Add(alreadyLoaded);
            }
            else
            {
                missingIds.Add(id);
            }
        }

        if (missingIds.Count == 0)
        {
            return products;
        }

        // One query for all of them (WHERE Id IN ...). An id that does not
        // exist is simply not returned; the domain reports it.
        // Not tracked by EF: the unit of work updates the stock itself.
        List<ProductDataModel> rows = await context.Products
            .AsNoTracking()
            .Where(product => missingIds.Contains(product.Id))
            .ToListAsync(cancellationToken);

        foreach (ProductDataModel row in rows)
        {
            Product product = DataModelMapper.ToAggregate(row);
            tracker.Track(product);
            products.Add(product);
        }

        return products;
    }

    // The ids are stored in upper case (Product.Create), and the client may
    // send prod-001: normalized here, so the database's collation does
    // not matter.
    private static string Normalize(string id)
    {
        string normalized = id.Trim().ToUpperInvariant();
        return normalized;
    }
}
