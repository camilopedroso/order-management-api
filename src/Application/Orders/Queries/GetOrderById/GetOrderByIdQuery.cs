using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Orders.Queries.GetOrderById;

/// <summary>One order, with its items.</summary>
/// <param name="OrderId">The id as the client wrote it: ORD-10001.</param>
public sealed record GetOrderByIdQuery(string OrderId)
    : IQuery<Result<OrderDto>>;
