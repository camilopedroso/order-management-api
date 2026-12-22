using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Orders.Commands.ShipOrder;

/// <summary>Marks the order as shipped.</summary>
/// <remarks>
///     Saga: runs step 5, the last one (see the remarks of <c>Order</c>).
///     <c>Order.CannotBeShipped</c> on a cancelled order means the customer
///     cancelled after the goods had already left: the consumer logs it,
///     because in a real system it would start a return. A
///     <c>ConcurrencyConflictException</c> is not caught: the message is
///     delivered again and the command runs on fresh data.
/// </remarks>
public sealed class ShipOrderCommandHandler(
    IOrderRepository orderRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<ShipOrderCommand, Result<OrderDto>>
{
    public async Task<Result<OrderDto>> Handle(
        ShipOrderCommand request,
        CancellationToken cancellationToken)
    {
        Order? order = await orderRepository.GetByIdAsync(
            request.OrderId, cancellationToken);

        if (order is null)
        {
            return Errors.Orders.NotFound;
        }

        Result<Order> orderResult = order.Ship();

        if (orderResult.IsError)
        {
            return Result<OrderDto>.Failure(orderResult.Errors);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        OrderDto orderDto = OrderDto.From(order);
        return orderDto;
    }
}
