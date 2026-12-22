using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Application.Orders.Commands.RejectOrderPayment;

/// <summary>
///     Rejects the order's payment and gives its stock back, in one
///     transaction.
/// </summary>
/// <remarks>
///     Saga: runs step 3b, the compensation: the stock reserved in step 1
///     is given back (see the remarks of <c>Order</c>).
///     <c>Order.CannotRejectPayment</c> means the customer cancelled first:
///     the stock already went back with the cancel, so there is nothing
///     left to do. A <c>ConcurrencyConflictException</c> is not caught: the
///     message is delivered again and the command runs on fresh data.
/// </remarks>
public sealed class RejectOrderPaymentCommandHandler(
    IOrderRepository orderRepository,
    IProductRepository productRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<RejectOrderPaymentCommand, Result<OrderDto>>
{
    public async Task<Result<OrderDto>> Handle(
        RejectOrderPaymentCommand request,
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

        Result<Order> orderResult = order.RejectPayment(products);

        if (orderResult.IsError)
        {
            return Result<OrderDto>.Failure(orderResult.Errors);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        OrderDto orderDto = OrderDto.From(order);
        return orderDto;
    }
}
