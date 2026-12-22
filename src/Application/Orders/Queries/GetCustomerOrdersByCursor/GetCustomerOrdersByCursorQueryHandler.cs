using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Application.Common.Paging;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Orders.Queries.GetCustomerOrdersByCursor;

/// <summary>
///     Reads a page of a customer's orders by cursor, through
///     <see cref="IOrderQueries"/>.
/// </summary>
public sealed class GetCustomerOrdersByCursorQueryHandler(
    IOrderQueries orderQueries)
    : IRequestHandler<
        GetCustomerOrdersByCursorQuery,
        Result<CursorPage<OrderSummaryDto>>>
{
    public async Task<Result<CursorPage<OrderSummaryDto>>> Handle(
        GetCustomerOrdersByCursorQuery request,
        CancellationToken cancellationToken)
    {
        OrderCursor? after = null;
        if (request.Cursor is not null)
        {
            after = OrderCursor.TryDecode(request.Cursor);

            // Refused, and not read as "no cursor": the client would get
            // the first page again and could loop forever.
            if (after is null)
            {
                return PagingErrors.InvalidCursor;
            }
        }

        // Trimmed, as Order.Place stores it.
        string customerId = request.CustomerId.Trim();

        CursorPage<OrderSummaryDto> page =
            await orderQueries.GetCustomerPageAfterAsync(
                customerId, after, request.PageSize, cancellationToken);

        return page;
    }
}
