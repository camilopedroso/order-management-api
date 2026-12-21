namespace OrderManagement.Domain.Common.Models;

/// <summary>
///     Something meaningful that happened in the domain. Raised by the
///     aggregates, written to the outbox by the unit of work in the same
///     transaction as the changes, and delivered to the handlers later, in
///     the background.
/// </summary>
public interface IDomainEvent;
