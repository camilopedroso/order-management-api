using OrderManagement.Application.Common.Exceptions;

namespace OrderManagement.Application.Common.Interfaces.Persistence;

/// <summary>
///     Commits, in a single transaction, every change tracked by the
///     repositories of the current scope.
/// </summary>
/// <remarks>
///     <para>
///         Only on the write side. The repositories add and track aggregates
///         but never save; a command handler decides when the work is done
///         and calls <see cref="SaveChangesAsync"/> once. Query handlers
///         never use it.
///     </para>
///     <para>
///         The same commit writes the domain events raised by the saved
///         aggregates as outbox rows, so the changes and their events exist
///         together or not at all. Handlers never publish anything
///         themselves; the outbox publishes after the commit.
///     </para>
/// </remarks>
public interface IUnitOfWork
{
    /// <summary>
    ///     Saves the tracked changes and their domain events in a single
    ///     transaction.
    /// </summary>
    /// <exception cref="UniqueConstraintViolationException">
    ///     A unique index was violated; the transaction was rolled back.
    /// </exception>
    /// <exception cref="ConcurrencyConflictException">
    ///     The order changed after it was read, or the stock is no longer
    ///     enough; the transaction was rolled back.
    /// </exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
