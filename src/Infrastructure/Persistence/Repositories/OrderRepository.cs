using Microsoft.EntityFrameworkCore;
using OrderManagement.Application.Common.Idempotency;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Infrastructure.Persistence.DataModels;

namespace OrderManagement.Infrastructure.Persistence.Repositories;

/// <summary>
///     The write side of the orders: loads and adds aggregates, and never
///     saves.
/// </summary>
/// <remarks>
///     Who saves: the <see cref="UnitOfWork"/>, when the handler calls it.
///     The repository only registers in the <see cref="AggregateChangeSet"/>
///     what it adds and what it loads.
/// </remarks>
internal sealed class OrderRepository(
    OrderManagementDbContext context,
    AggregateChangeSet changes) : IOrderRepository
{
    public async Task<Order?> GetByIdAsync(
        OrderId id,
        CancellationToken cancellationToken)
    {
        // Already loaded in this request: the same object, never a second
        // copy (identity map).
        Order? alreadyLoaded = changes.FindOrder(id);
        if (alreadyLoaded is not null)
        {
            return alreadyLoaded;
        }

        // Tracked: EF keeps the row, and the unit of work copies to it what
        // changes in the aggregate.
        long number = id.Number;
        OrderDataModel? row = await context.Orders
            .Include(order => order.Items)
            .SingleOrDefaultAsync(
                order => order.Id == number, cancellationToken);
        if (row is null)
        {
            return null;
        }

        Order order = DataModelMapper.ToAggregate(row);
        changes.Track(order, row);
        return order;
    }

    public void Add(Order order, IdempotencyKey idempotencyKey)
    {
        changes.Add(order, idempotencyKey);
    }
}
