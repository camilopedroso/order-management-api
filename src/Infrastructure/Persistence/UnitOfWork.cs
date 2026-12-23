using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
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
///     A coupling we know about: this class knows the products and how
///     their stock is saved, which a unit of work should not need to know.
///     The business rules stay in the domain; only the way to save is here.
///     Why we accept it: there are only two aggregates, and the time for
///     this assessment is short. In a production system, the stock would
///     be saved by a class of its own, called here in the same transaction.
/// </remarks>
internal sealed class UnitOfWork(
    OrderManagementDbContext context,
    DomainObjectTracker tracker,
    TimeProvider timeProvider) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        // The new orders become rows, here, at save time, so that nothing
        // changed after the repository's Add is left out.
        List<AddedOrder> added = [.. tracker.AddedOrders];
        AddNewOrders(added);

        List<LoadedOrder> orders = [.. tracker.LoadedOrders];
        CopyStatusToRows(orders);

        List<StockChange> stockChanges = FindStockChanges();

        // Rows of the outbox, tracked before the save, so the same
        // SaveChanges inserts them with the changes that raised them.
        AddEventsToOutbox(orders);

        try
        {
            await SaveInTransactionAsync(stockChanges, cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            // The order's row version changed after it was read: another
            // request changed the same order first. Nothing was saved.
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

        // Only now is it certain that everything was saved: EF forgets the
        // pending changes, and the products' stock becomes the saved one.
        context.ChangeTracker.AcceptAllChanges();
        foreach (LoadedProduct item in tracker.LoadedProducts)
        {
            item.SavedStock = item.Product.StockQuantity;
        }
    }

    // Everything in one transaction: the tracked rows first, the stock last.
    // Why the strategy: EnableRetryOnFailure (see DependencyInjection) can
    // only repeat a transaction that it runs from the beginning.
    // Why the stock is last: its rows are the ones other orders wait for,
    // so they stay locked for as short a time as possible. And a repeated
    // idempotency key is refused before any stock is touched.
    private async Task SaveInTransactionAsync(
        List<StockChange> stockChanges,
        CancellationToken cancellationToken)
    {
        IExecutionStrategy strategy =
            context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(SaveOnceAsync, cancellationToken);

        async Task SaveOnceAsync(CancellationToken token)
        {
            // Disposed without a commit, it rolls everything back.
            await using IDbContextTransaction transaction =
                await context.Database.BeginTransactionAsync(token);

            // false: the changes stay pending in EF, so that a second
            // attempt sends them again.
            await context.SaveChangesAsync(
                acceptAllChangesOnSuccess: false, token);

            foreach (StockChange change in stockChanges)
            {
                await ApplyStockChangeAsync(change, token);
            }

            // Commits together, or not at all:
            // - the orders, new or changed, and the items of the new ones;
            // - the outbox messages of their events;
            // - the inbox row, if a message from RabbitMQ started this;
            // - the stock of their products.
            await transaction.CommitAsync(token);
        }
    }

    // UPDATE ... SET StockQuantity = StockQuantity + @change
    // WHERE Id = @id AND StockQuantity + @change >= 0
    // Why not save the new value the aggregate calculated: it comes from a
    // stock read earlier, and would erase what another order took since
    // then. Here the database adds to the current value, so two orders for
    // the same product both succeed while there is stock for both.
    private async Task ApplyStockChangeAsync(
        StockChange change,
        CancellationToken cancellationToken)
    {
        string productId = change.ProductId;
        int units = change.Units;

        int updated = await context.Products
            .Where(product => product.Id == productId
                && product.StockQuantity + units >= 0)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    product => product.StockQuantity,
                    product => product.StockQuantity + units),
                cancellationToken);

        // No row: other orders took the units between the read and now.
        if (updated == 0)
        {
            throw new ConcurrencyConflictException(
                $"The stock of {productId} is no longer enough.");
        }
    }

    // How much each loaded product changed since it was read or last saved.
    // Always in the order of the ids: two orders for the same two products
    // lock them in the same sequence, so neither holds what the other one
    // waits for (a deadlock).
    private List<StockChange> FindStockChanges()
    {
        List<StockChange> stockChanges = [];
        foreach (LoadedProduct item in tracker.LoadedProducts)
        {
            int units = item.Product.StockQuantity - item.SavedStock;
            if (units != 0)
            {
                StockChange change = new(item.Product.Id, units);
                stockChanges.Add(change);
            }
        }

        List<StockChange> ordered =
        [
            .. stockChanges.OrderBy(
                change => change.ProductId, StringComparer.Ordinal)
        ];
        return ordered;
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
            tracker.Track(item.Order, row);
        }

        tracker.ClearAdded();
    }

    // Where our tracker and EF's meet. Ours keeps the aggregates (Order);
    // EF's keeps only the rows (OrderDataModel), so it does not see what
    // changed in an aggregate until it is copied to the row.
    // What happens next: SaveChangesAsync finds the changed row and sends
    // UPDATE ... SET Status = @new WHERE Id = @id AND RowVersion = @read
    // Why RowVersion: if another request changed the order after it was
    // read, no row matches, and EF throws DbUpdateConcurrencyException.
    private static void CopyStatusToRows(List<LoadedOrder> orders)
    {
        foreach (LoadedOrder item in orders)
        {
            DataModelMapper.CopyStatusToRow(item.Order, item.Row);
        }
    }

    private void AddEventsToOutbox(List<LoadedOrder> orders)
    {
        // Read once, so every message of this save has the same time.
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

        foreach (LoadedOrder item in orders)
        {
            IReadOnlyList<IDomainEvent> domainEvents =
                item.Order.GetDomainEvents();
            foreach (IDomainEvent domainEvent in domainEvents)
            {
                OutboxMessage message =
                    OutboxMessageFactory.Create(domainEvent, utcNow);
                context.OutboxMessages.Add(message);
            }

            // Cleared before the save, so a second save does not add the
            // same events again. If this save fails, the request fails with
            // it, and the events are not needed any more.
            item.Order.ClearDomainEvents();
        }
    }

    // Units is negative for a reservation and positive for a release.
    private sealed record StockChange(string ProductId, int Units);
}
