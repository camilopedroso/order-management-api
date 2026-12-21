namespace OrderManagement.Domain.Common.Models;

/// <summary>
///     The entry point of a consistency boundary. Only aggregate roots are
///     loaded and saved by the repositories, and only they raise domain
///     events.
/// </summary>
/// <remarks>
///     Raising an event only records it in memory, in the aggregate. The
///     domain never publishes anything: when the command handler commits,
///     the unit of work reads the pending events, writes them to the outbox
///     in the same transaction as the aggregate's changes and clears them.
///     Later, the outbox background service delivers them to their handlers.
/// </remarks>
public abstract class AggregateRoot<TId> : Entity<TId>
    where TId : notnull
{
    // Events raised since the aggregate was created or loaded, in the order
    // they happened. They are not stored with the aggregate: they only
    // travel to the outbox.
    private readonly List<IDomainEvent> _domainEvents = [];

    protected AggregateRoot(TId id) : base(id)
    {
    }

    // Methods instead of a property: GetDomainEvents returns a new copy on
    // each call, and a method makes that clear (a property is expected to
    // return the same object every time).

    /// <summary>
    ///     The events raised and not yet written to the outbox. Returns a
    ///     copy, so that callers cannot change the aggregate's list.
    /// </summary>
    public IReadOnlyList<IDomainEvent> GetDomainEvents()
    {
        List<IDomainEvent> copy = [.. _domainEvents];
        return copy;
    }

    /// <summary>
    ///     Called by the unit of work once the events are in the outbox, so
    ///     that a later save of the same aggregate does not write them again.
    /// </summary>
    public void ClearDomainEvents()
    {
        _domainEvents.Clear();
    }

    /// <summary>
    ///     Records that something happened to this aggregate. Protected: only
    ///     the aggregate itself decides which events it raises.
    /// </summary>
    protected void RaiseDomainEvent(IDomainEvent domainEvent)
    {
        _domainEvents.Add(domainEvent);
    }
}
