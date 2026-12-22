using OrderManagement.Application.Common.Paging;
using OrderManagement.Application.Orders;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Common.Interfaces.Persistence;

/// <summary>
///     The read side of the orders: returns read models straight from the
///     database, without loading or tracking aggregates.
/// </summary>
/// <remarks>
///     The CQRS split: query handlers depend only on this interface, and
///     command handlers use <see cref="IOrderRepository"/>. Reads skip the
///     domain model entirely: no aggregate is built, no invariant runs, and
///     only the columns the read model needs are read.
/// </remarks>
public interface IOrderQueries
{
    /// <returns><see langword="null"/> when no order has this id.</returns>
    Task<OrderDto?> GetByIdAsync(
        OrderId id,
        CancellationToken cancellationToken);

    /// <summary>
    ///     One page of a customer's orders, newest first, and the total.
    /// </summary>
    /// <param name="customerId">The customer, as stored (trimmed).</param>
    /// <param name="page">The page number, from 1 (already validated).</param>
    /// <param name="pageSize">Orders per page (already validated).</param>
    /// <param name="cancellationToken">The request's token.</param>
    Task<PagedResult<OrderSummaryDto>> GetCustomerPageAsync(
        string customerId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    /// <summary>
    ///     The customer's orders that come after a position in the list,
    ///     newest first.
    /// </summary>
    /// <param name="customerId">The customer, as stored (trimmed).</param>
    /// <param name="after">
    ///     The last order already read; <see langword="null"/> to start from
    ///     the newest.
    /// </param>
    /// <param name="pageSize">Orders per page (already validated).</param>
    /// <param name="cancellationToken">The request's token.</param>
    Task<CursorPage<OrderSummaryDto>> GetCustomerPageAfterAsync(
        string customerId,
        OrderCursor? after,
        int pageSize,
        CancellationToken cancellationToken);

    /// <summary>
    ///     The order this customer created with this idempotency key, if
    ///     there is one.
    /// </summary>
    /// <remarks>
    ///     Used by a command (<c>PlaceOrderCommandHandler</c>) and not by a
    ///     query: it only reads, so it belongs here, on the read side.
    /// </remarks>
    /// <returns><see langword="null"/> when the key is new.</returns>
    Task<IdempotentOrder?> FindByIdempotencyKeyAsync(
        string customerId,
        string idempotencyKey,
        CancellationToken cancellationToken);
}
