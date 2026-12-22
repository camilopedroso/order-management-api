using OrderManagement.Application.Common.Messaging;
using OrderManagement.Application.Common.Paging;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Orders.Queries.GetCustomerOrdersByCursor;

/// <summary>
///     The next orders of a customer's list, newest first, starting after a
///     cursor.
/// </summary>
/// <param name="CustomerId">The customer, as the client wrote it.</param>
/// <param name="Cursor">
///     The <c>NextCursor</c> of the previous page; <see langword="null"/>
///     for the first page.
/// </param>
/// <param name="PageSize">
///     Orders per page, at most <see cref="PagedResult{T}.MaxPageSize"/>.
/// </param>
public sealed record GetCustomerOrdersByCursorQuery(
    string CustomerId,
    string? Cursor,
    int PageSize) : IQuery<Result<CursorPage<OrderSummaryDto>>>;
