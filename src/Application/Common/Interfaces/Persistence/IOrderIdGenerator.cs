using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Common.Interfaces.Persistence;

/// <summary>
///     Gives the id of the next order: ORD-10001, ORD-10002...
/// </summary>
/// <remarks>
///     Implemented with a database sequence, which hands out each number
///     only once, even to concurrent requests, and never takes it back: a
///     refused order leaves a gap.
/// </remarks>
public interface IOrderIdGenerator
{
    Task<OrderId> NextAsync(CancellationToken cancellationToken);
}
