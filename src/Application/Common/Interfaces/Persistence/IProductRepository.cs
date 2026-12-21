using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Application.Common.Interfaces.Persistence;

/// <summary>
///     The write side of the products: loads and tracks the
///     <see cref="Product"/> aggregates whose stock an order reserves or
///     gives back.
/// </summary>
public interface IProductRepository
{
    /// <summary>
    ///     The products with these ids, ignoring case. A missing id is simply
    ///     not in the list: <c>Order.Place</c> reports it.
    /// </summary>
    Task<IReadOnlyList<Product>> GetByIdsAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken cancellationToken);
}
