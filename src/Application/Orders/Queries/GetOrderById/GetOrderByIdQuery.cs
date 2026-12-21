using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Orders.Queries.GetOrderById;

/// <summary>One order of the customer, with its items.</summary>
/// <param name="OrderId">The id as the client wrote it: ORD-10001.</param>
/// <param name="CustomerId">
///     The authenticated customer, from the access token: only their own
///     orders are found.
/// </param>
public sealed record GetOrderByIdQuery(string OrderId, string CustomerId)
    : IQuery<Result<OrderDto>>;
