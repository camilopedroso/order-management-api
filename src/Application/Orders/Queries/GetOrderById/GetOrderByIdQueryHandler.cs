using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Orders.Queries.GetOrderById;

/// <summary>
///     Reads an order through <see cref="IOrderQueries"/>: no aggregate is
///     built and nothing is tracked.
/// </summary>
public sealed class GetOrderByIdQueryHandler(IOrderQueries orderQueries)
    : IRequestHandler<GetOrderByIdQuery, Result<OrderDto>>
{
    public async Task<Result<OrderDto>> Handle(
        GetOrderByIdQuery request,
        CancellationToken cancellationToken)
    {
        // A malformed id is just an order that does not exist: 404.
        if (!OrderId.TryParse(request.OrderId, out OrderId? id))
        {
            return Errors.Orders.NotFound;
        }

        OrderDto? order =
            await orderQueries.GetByIdAsync(id!, cancellationToken);

        if (order is null)
        {
            return Errors.Orders.NotFound;
        }

        return order;
    }
}
