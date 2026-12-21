using OrderManagement.Application.Common.Exceptions;
using OrderManagement.Application.Common.Idempotency;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Application.Orders.Commands.PlaceOrder;

/// <summary>
///     Places an order exactly once per idempotency key: reserves the stock,
///     saves the order with its key and its <c>OrderCreated</c> event in one
///     transaction, and answers a repeated request with the order already
///     created.
/// </summary>
/// <remarks>
///     <para>
///         Saga: runs step 1, the first local transaction; the
///         OrderCreated event in the outbox starts step 2 in the payment
///         service (see the remarks of <c>Order</c>).
///     </para>
///     <para>
///         Duplicates are stopped in two places. The lookup at the start is
///         the fast path for an ordinary retry. Two identical requests at
///         the same instant both pass it; the unique index on (customer id,
///         key) lets only one of them save, and the other one, on
///         <see cref="UniqueConstraintViolationException"/>, looks again and
///         returns the winner's order.
///     </para>
///     <para>
///         The endpoint turns the result into HTTP: a new order is 201, a
///         replay is 200, a reused key with another request is 422, the
///         input errors are 400 and the lack of stock is 409.
///     </para>
/// </remarks>
public sealed class PlaceOrderCommandHandler(
    IOrderRepository orderRepository,
    IProductRepository productRepository,
    IOrderQueries orderQueries,
    IOrderIdGenerator orderIdGenerator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>>
{
    public async Task<Result<PlacedOrder>> Handle(
        PlaceOrderCommand request,
        CancellationToken cancellationToken)
    {
        string requestHash = RequestFingerprint.Compute(request);

        Result<PlacedOrder>? previous =
            await FindPreviousAsync(request, requestHash, cancellationToken);

        if (previous is not null)
        {
            return previous;
        }

        List<string> productIds =
        [
            .. request.Items
                .Select(item => item.ProductId)
                .Distinct(StringComparer.OrdinalIgnoreCase)
        ];
        IReadOnlyList<Product> products = await productRepository
            .GetByIdsAsync(productIds, cancellationToken);

        // Taken before Place: the domain has no database. A refused order
        // leaves a gap in the sequence, which is harmless.
        OrderId id = await orderIdGenerator.NextAsync(cancellationToken);
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<RequestedItem> requestedItems =
            [.. request.Items.Select(ToRequestedItem)];

        Result<Order> placed = Order.Place(
            id, request.CustomerId, requestedItems, products, now);

        if (placed.IsError)
        {
            return Result<PlacedOrder>.Failure(placed.Errors);
        }

        Order order = placed.Value;
        IdempotencyKey key = new(request.IdempotencyKey, requestHash);
        orderRepository.Add(order, key);

        try
        {
            // The order, the stock of its products and the OrderCreated
            // event (in the outbox) are saved together, or not at all.
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // A concurrent request with the same key saved first. Its order
            // is the one to return; the unique index on the key is the only
            // one an insert of an order can break.
            Result<PlacedOrder>? winner = await FindPreviousAsync(
                request, requestHash, cancellationToken);

            if (winner is null)
            {
                throw;
            }

            return winner;
        }
        catch (ConcurrencyConflictException)
        {
            // Another order changed the stock of one of these products
            // after it was read. Nothing was saved.
            // Why look for a winner here too: the other order may be this
            // same request, sent twice. Then this save fails on the stock's
            // row version before it even reaches the unique index on the
            // key.
            Result<PlacedOrder>? winner = await FindPreviousAsync(
                request, requestHash, cancellationToken);
            if (winner is not null)
            {
                return winner;
            }

            // A different order: with the same key, a retry is safe.
            return ConcurrencyErrors.Conflict;
        }

        OrderDto dto = OrderDto.From(order);
        PlacedOrder created = new(dto, IsReplay: false);

        return created;
    }

    // The order created earlier with this key: a replay when the request is
    // the same, an error when it is not, and null when the key is new.
    private async Task<Result<PlacedOrder>?> FindPreviousAsync(
        PlaceOrderCommand request,
        string requestHash,
        CancellationToken cancellationToken)
    {
        // Trimmed, as Order.Place stores it.
        string customerId = request.CustomerId.Trim();
        IdempotentOrder? previous =
            await orderQueries.FindByIdempotencyKeyAsync(
                customerId, request.IdempotencyKey, cancellationToken);

        if (previous is null)
        {
            return null;
        }

        if (previous.RequestHash != requestHash)
        {
            return IdempotencyErrors.KeyReused;
        }

        // The order as it is now, which may no longer be Pending.
        PlacedOrder replay = new(previous.Order, IsReplay: true);
        return replay;
    }

    private static RequestedItem ToRequestedItem(PlaceOrderItem item)
    {
        RequestedItem requested = new(item.ProductId, item.Quantity);
        return requested;
    }
}
