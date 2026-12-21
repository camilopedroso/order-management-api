using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Application.Common.Paging;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Orders.Queries.GetCustomerOrders;

/// <summary>
///     Reads a page of a customer's orders through
///     <see cref="IOrderQueries"/>. A customer with no orders gets an empty
///     page, not a 404: the list exists, it is just empty.
/// </summary>
public sealed class GetCustomerOrdersQueryHandler(IOrderQueries orderQueries)
    : IRequestHandler<
        GetCustomerOrdersQuery,
        Result<PagedResult<OrderSummaryDto>>>
{
    public async Task<Result<PagedResult<OrderSummaryDto>>> Handle(
        GetCustomerOrdersQuery request,
        CancellationToken cancellationToken)
    {
        // Trimmed, as Order.Place stores it.
        string customerId = request.CustomerId.Trim();

        PagedResult<OrderSummaryDto> page =
            await orderQueries.GetCustomerPageAsync(
                customerId,
                request.Page,
                request.PageSize,
                cancellationToken);

        return page;
    }
}
