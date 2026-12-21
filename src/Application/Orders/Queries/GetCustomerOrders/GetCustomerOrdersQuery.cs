using OrderManagement.Application.Common.Messaging;
using OrderManagement.Application.Common.Paging;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Orders.Queries.GetCustomerOrders;

/// <summary>One page of a customer's orders, newest first.</summary>
/// <param name="CustomerId">The customer, as the client wrote it.</param>
/// <param name="Page">The page number, from 1.</param>
/// <param name="PageSize">
///     Orders per page, at most <see cref="PagedResult{T}.MaxPageSize"/>.
/// </param>
public sealed record GetCustomerOrdersQuery(
    string CustomerId,
    int Page,
    int PageSize) : IQuery<Result<PagedResult<OrderSummaryDto>>>;
