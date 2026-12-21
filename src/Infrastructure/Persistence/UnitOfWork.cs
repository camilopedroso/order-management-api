using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Application.Common.Exceptions;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Domain.Common.Models;
using OrderManagement.Infrastructure.Outbox;
using OrderManagement.Infrastructure.Persistence.DataModels;

namespace OrderManagement.Infrastructure.Persistence;

/// <summary>
///     Saves, in one transaction, everything the repositories registered in
///     the request: the new orders, the changed orders and products, and the
///     messages of their domain events (the outbox).
/// </summary>
/// <remarks>
///     Why one transaction: the order, its stock and its message are saved
///     together or not at all. There is never an order without its
///     reserved stock, nor a saved change whose message was lost.
///     Who calls it: the command handlers, once per command; the
///     repositories never save.
///     What it translates: EF's and SqlClient's exceptions become the
///     Application's own, because the Application does not know them.
/// </remarks>
internal sealed class UnitOfWork(
    OrderManagementDbContext context,
    AggregateChangeSet changes,
    TimeProvider timeProvider) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        // The new orders become rows, here, at save time, so that nothing
        // changed after the repository's Add is left out.
        List<AddedOrder> added = [.. changes.AddedOrders];
        AddNewOrders(added);

        List<LoadedOrder> orders = [.. changes.LoadedOrders];
        List<LoadedProduct> products = [.. changes.LoadedProducts];
        CopyChanges(orders, products);

        // Rows of the outbox, tracked before the save, so the same
        // SaveChanges inserts them with the changes that raised them.
        AddEventsToOutbox(orders);

        try
        {
            // One SaveChanges is one transaction. Transient SQL failures
            // are retried by EnableRetryOnFailure (see DependencyInjection).
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            // A row version changed after the row was read: another request
            // changed the same order or product first. Nothing was saved.
            throw new ConcurrencyConflictException(
                exception.Message, exception);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException sqlException
                && SqlServerErrors.IsUniqueViolation(sqlException))
        {
            // A unique index refused the row: in practice, the same
            // idempotency key saved first by a concurrent request.
            throw new UniqueConstraintViolationException(
                sqlException.Message, exception);
        }
    }

    // Each new order goes to EF and, from then on, is tracked like a loaded
    // one: a second save in the same request saves its later changes.
    private void AddNewOrders(List<AddedOrder> added)
    {
        foreach (AddedOrder item in added)
        {
            OrderDataModel row =
                DataModelMapper.ToDataModel(item.Order, item.Key);
            context.Orders.Add(row);
            changes.Track(item.Order, row);
        }

        changes.ClearAdded();
    }

    private static void CopyChanges(
        List<LoadedOrder> orders,
        List<LoadedProduct> products)
    {
        foreach (LoadedOrder item in orders)
        {
            DataModelMapper.CopyChanges(item.Order, item.Row);
        }

        foreach (LoadedProduct item in products)
        {
            DataModelMapper.CopyChanges(item.Product, item.Row);
        }
    }

    private void AddEventsToOutbox(List<LoadedOrder> orders)
    {
        // Read once, so every message of this save has the same time.
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        foreach (LoadedOrder item in orders)
        {
            IReadOnlyList<IDomainEvent> domainEvents =
                item.Order.GetDomainEvents();
            foreach (IDomainEvent domainEvent in domainEvents)
            {
                OutboxMessage message =
                    OutboxMessageFactory.Create(domainEvent, now);
                context.OutboxMessages.Add(message);
            }

            // Cleared before the save, so a second save does not add the
            // same events again. If this save fails, the request fails with
            // it, and the events are not needed any more.
            item.Order.ClearDomainEvents();
        }
    }
}
