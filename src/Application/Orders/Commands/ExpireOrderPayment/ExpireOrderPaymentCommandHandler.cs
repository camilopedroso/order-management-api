using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Application.Orders.Commands.ExpireOrderPayment;

/// <summary>
///     Cancels an order still waiting for its payment, gives the stock back
///     and saves the <c>OrderCancelled</c> event, in one transaction.
/// </summary>
/// <remarks>
///     Saga: a compensation, as the rejected payment is (see the remarks
///     of <c>Order</c>).
///     <c>Order.CannotExpirePayment</c> means the answer arrived just in
///     time, or the customer cancelled first: there is nothing left to do.
///     A <c>ConcurrencyConflictException</c> is not caught: the worker
///     looks for the late orders again, and decides on fresh data.
/// </remarks>
public sealed class ExpireOrderPaymentCommandHandler(
    IOrderRepository orderRepository,
    IProductRepository productRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<ExpireOrderPaymentCommand, Result<OrderDto>>
{
    public async Task<Result<OrderDto>> Handle(
        ExpireOrderPaymentCommand request,
        CancellationToken cancellationToken)
    {
        Order? order = await orderRepository.GetByIdAsync(
            request.OrderId, cancellationToken);

        if (order is null)
        {
            return Errors.Orders.NotFound;
        }

        List<string> productIds =
            [.. order.Items.Select(orderItem => orderItem.ProductId)];
        IReadOnlyList<Product> products = await productRepository
            .GetByIdsAsync(productIds, cancellationToken);

        Result<Order> orderResult = order.ExpirePayment(products);

        if (orderResult.IsError)
        {
            return Result<OrderDto>.Failure(orderResult.Errors);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        OrderDto orderDto = OrderDto.From(order);
        return orderDto;
    }
}
