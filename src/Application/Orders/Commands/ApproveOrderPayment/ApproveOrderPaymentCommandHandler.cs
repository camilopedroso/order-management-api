using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Orders.Commands.ApproveOrderPayment;

/// <summary>
///     Confirms the order and saves the <c>OrderConfirmed</c> event in the
///     same transaction.
/// </summary>
/// <remarks>
///     Saga: runs step 3a, the local transaction of the orders after the
///     payment was approved (see the remarks of <c>Order</c>).
///     An error here is information for the consumer, not a failure to
///     retry: <c>Order.CannotBeConfirmed</c> means the customer cancelled
///     while the payment was being processed, and the money must be
///     refunded. A <c>ConcurrencyConflictException</c> is not caught: the
///     message is delivered again and the command runs on fresh data.
/// </remarks>
public sealed class ApproveOrderPaymentCommandHandler(
    IOrderRepository orderRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<ApproveOrderPaymentCommand, Result<OrderDto>>
{
    public async Task<Result<OrderDto>> Handle(
        ApproveOrderPaymentCommand request,
        CancellationToken cancellationToken)
    {
        Order? order = await orderRepository.GetByIdAsync(
            request.OrderId, cancellationToken);

        if (order is null)
        {
            return Errors.Orders.NotFound;
        }

        Result<Order> orderResult = order.Confirm();

        if (orderResult.IsError)
        {
            return Result<OrderDto>.Failure(orderResult.Errors);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        OrderDto orderDto = OrderDto.From(order);
        return orderDto;
    }
}
