using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrderManagement.Application.Common.Exceptions;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Orders.Commands.ExpireOrderPayment;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Infrastructure.Persistence;

namespace OrderManagement.Infrastructure.PaymentDeadline;

/// <summary>
///     Cancels the orders whose payment got no answer in time, and gives
///     their stock back.
/// </summary>
/// <remarks>
///     Why: a payment whose attempts ran out ends in the dead-letter queue,
///     and no answer ever comes. Without a deadline, the order would stay
///     Pending forever, holding stock that nobody is going to buy.
///     Why a worker that polls, and not a timer per order: the creation
///     time is in the database, so a restart loses nothing.
///     What happens if the payment is approved after the deadline: the
///     order stays Cancelled, and the consumer logs that the payment must
///     be refunded.
///     With more than one instance of the API, two workers may pick the same
///     order: the row version lets only one of them cancel it.
/// </remarks>
internal sealed class PaymentDeadlineWorker(
    PaymentDeadlineSettings settings,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<PaymentDeadlineWorker> logger) : BackgroundService
{
    // How often the late orders are looked for: an order is cancelled at
    // most about 5 seconds after its deadline.
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(5);

    private const int BatchSize = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ExpireLateOrdersAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // The database is down, for example: the next round tries
                // again.
                logger.LogError(
                    exception, "The payment deadlines could not be checked");
            }

            await DelayAsync(PollingInterval, stoppingToken);
        }
    }

    private async Task ExpireLateOrdersAsync(
        CancellationToken cancellationToken)
    {
        List<long> late = await FindLateAsync(cancellationToken);

        foreach (long number in late)
        {
            OrderId orderId = OrderId.FromNumber(number);
            await ExpireAsync(orderId, cancellationToken);
        }
    }

    // Served by the filtered index IX_Orders_Pending.
    private async Task<List<long>> FindLateAsync(
        CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        OrderManagementDbContext context = scope.ServiceProvider
            .GetRequiredService<OrderManagementDbContext>();
        DateTimeOffset now = timeProvider.GetUtcNow();
        DateTimeOffset deadline = now - settings.Timeout;

        List<long> late = await context.Orders
            .Where(order => order.Status == nameof(OrderStatus.Pending)
                && order.CreatedAt <= deadline)
            .OrderBy(order => order.CreatedAt)
            .Select(order => order.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        return late;
    }

    // A scope per order, like a request: a failed save leaves nothing
    // behind for the next one.
    private async Task ExpireAsync(
        OrderId orderId,
        CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IRequestHandler<ExpireOrderPaymentCommand, Result<OrderDto>> handler =
            scope.ServiceProvider.GetRequiredService<
                IRequestHandler<ExpireOrderPaymentCommand, Result<OrderDto>>>();
        ExpireOrderPaymentCommand command = new(orderId);

        try
        {
            Result<OrderDto> result =
                await handler.Handle(command, cancellationToken);
            if (result.IsError)
            {
                // It left Pending since it was found; the decorator already
                // logged the code.
                return;
            }
        }
        catch (ConcurrencyConflictException)
        {
            // The order, or the stock of its products, changed at the same
            // moment; the next round reads it again.
            logger.LogInformation(
                "Order {OrderId} changed while its payment expired; it will "
                    + "be read again",
                orderId);
            return;
        }

        logger.LogWarning(
            "Order {OrderId} got no payment answer within {Timeout}: it was "
                + "cancelled, and its stock given back",
            orderId,
            settings.Timeout);
    }

    private static async Task DelayAsync(
        TimeSpan delay,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Stopping: the loop ends.
        }
    }
}
