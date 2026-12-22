using OrderManagement.Application.Common.Exceptions;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Application.Orders.Commands.CancelOrder;

/// <summary>
///     Cancels an order while its status allows it (Pending or Confirmed),
///     gives the stock back and saves the <c>OrderCancelled</c> event, which
///     tells the warehouse to drop the shipment.
/// </summary>
/// <remarks>
///     The endpoint turns the result into HTTP: 200 with the cancelled
///     order, 404 when the id does not exist (or is not an order id, or
///     the order belongs to another customer, for the reason given in
///     <c>GetOrderByIdQueryHandler</c>), and
///     409 when the status does not allow it (Shipped, Cancelled,
///     PaymentRejected) or the data changed at the same time.
/// </remarks>
public sealed class CancelOrderCommandHandler(
    IOrderRepository orderRepository,
    IProductRepository productRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<CancelOrderCommand, Result<OrderDto>>
{
    public async Task<Result<OrderDto>> Handle(
        CancelOrderCommand request,
        CancellationToken cancellationToken)
    {
        // A malformed id is just an order that does not exist: 404.
        if (!OrderId.TryParse(request.OrderId, out OrderId? id))
        {
            return Errors.Orders.NotFound;
        }

        Order? order =
            await orderRepository.GetByIdAsync(id!, cancellationToken);

        bool isOwner = order is not null
            && order.CustomerId == request.CustomerId;
        if (!isOwner)
        {
            return Errors.Orders.NotFound;
        }

        List<string> productIds =
            [.. order!.Items.Select(orderItem => orderItem.ProductId)];
        IReadOnlyList<Product> products = await productRepository
            .GetByIdsAsync(productIds, cancellationToken);

        Result<Order> orderResult = order!.Cancel(products);

        if (orderResult.IsError)
        {
            return Result<OrderDto>.Failure(orderResult.Errors);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            // The order changed after it was read: for example, the
            // payment was approved at this very moment.
            return ConcurrencyErrors.Conflict;
        }

        OrderDto orderDto = OrderDto.From(order);
        return orderDto;
    }
}
