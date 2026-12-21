using OrderManagement.Application.Common.Idempotency;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Common.Interfaces.Persistence;

/// <summary>
///     The write side of the orders: loads and tracks <see cref="Order"/>
///     aggregates. Changes are only saved when
///     <see cref="IUnitOfWork.SaveChangesAsync"/> is called. Reads that only
///     show data go through <see cref="IOrderQueries"/>.
/// </summary>
/// <remarks>
///     Used only by the command handlers (an architecture test keeps the
///     queries away from it). It exposes only what the commands need, not a
///     generic CRUD surface.
/// </remarks>
public interface IOrderRepository
{
    /// <summary>
    ///     Loads an order for a command that is going to change it. Whatever
    ///     changes in it is saved by the next
    ///     <see cref="IUnitOfWork.SaveChangesAsync"/>: there is no Update
    ///     method.
    /// </summary>
    /// <returns><see langword="null"/> when no order has this id.</returns>
    Task<Order?> GetByIdAsync(OrderId id, CancellationToken cancellationToken);

    /// <summary>
    ///     Tracks a new order, to be inserted by the next
    ///     <see cref="IUnitOfWork.SaveChangesAsync"/>, with the idempotency
    ///     key of the request that created it. Nothing reaches the database
    ///     here, which is why the method is synchronous.
    /// </summary>
    void Add(Order order, IdempotencyKey idempotencyKey);
}
