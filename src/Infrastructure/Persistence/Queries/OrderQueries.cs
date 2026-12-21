using Microsoft.EntityFrameworkCore;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Paging;
using OrderManagement.Application.Orders;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Infrastructure.Persistence.DataModels;

namespace OrderManagement.Infrastructure.Persistence.Queries;

/// <summary>
///     The read side of the orders: reads the tables straight into DTOs,
///     without the aggregates and without tracking.
/// </summary>
/// <remarks>
///     Why not through the aggregates (CQRS): a read changes nothing, so it
///     needs neither the business rules nor EF's change tracker; it selects
///     the columns the answer needs, and nothing else.
/// </remarks>
internal sealed class OrderQueries(OrderManagementDbContext context)
    : IOrderQueries
{
    public async Task<OrderDto?> GetByIdAsync(
        OrderId id,
        CancellationToken cancellationToken)
    {
        long number = id.Number;
        OrderDataModel? row = await context.Orders
            .AsNoTracking()
            .Include(order => order.Items)
            .SingleOrDefaultAsync(
                order => order.Id == number, cancellationToken);
        if (row is null)
        {
            return null;
        }

        OrderDto dto = ToDto(row);
        return dto;
    }

    public async Task<PagedResult<OrderSummaryDto>> GetCustomerPageAsync(
        string customerId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        IQueryable<OrderDataModel> customerOrders = context.Orders
            .AsNoTracking()
            .Where(order => order.CustomerId == customerId);

        // Two round trips: the COUNT, then the page.
        int totalCount = await customerOrders.CountAsync(cancellationToken);

        // Newest first; the Id breaks ties between orders created at the
        // same instant, so an order never shows on two pages, or on none.
        // The index on (CustomerId, CreatedAt DESC, Id DESC) serves both.
        int offset = PagedResult<OrderSummaryDto>.Offset(page, pageSize);
        List<OrderSummaryRow> rows = await customerOrders
            .OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.Id)
            .Skip(offset)
            .Take(pageSize)
            .Select(order => new OrderSummaryRow(
                order.Id,
                order.CustomerId,
                order.Status,
                order.TotalAmount,
                order.CreatedAt,
                order.Items.Count))
            .ToListAsync(cancellationToken);

        List<OrderSummaryDto> items = [.. rows.Select(ToSummaryDto)];
        PagedResult<OrderSummaryDto> result =
            new(items, page, pageSize, totalCount);
        return result;
    }

    public async Task<IdempotentOrder?> FindByIdempotencyKeyAsync(
        string customerId,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        // Served by the unique index on (CustomerId, IdempotencyKey).
        OrderDataModel? row = await context.Orders
            .AsNoTracking()
            .Include(order => order.Items)
            .SingleOrDefaultAsync(
                order => order.CustomerId == customerId
                    && order.IdempotencyKey == idempotencyKey,
                cancellationToken);
        if (row is null)
        {
            return null;
        }

        OrderDto dto = ToDto(row);
        IdempotentOrder found = new(dto, row.RequestHash);
        return found;
    }

    private static OrderDto ToDto(OrderDataModel row)
    {
        List<OrderItemDto> items =
        [
            .. row.Items
                .OrderBy(item => item.LineNumber)
                .Select(ToItemDto)
        ];
        string id = FormatId(row.Id);

        OrderDto dto = new(
            id,
            row.CustomerId,
            row.Status,
            row.TotalAmount,
            row.CreatedAt,
            items);
        return dto;
    }

    // The same rule as OrderItem.Subtotal.
    private static OrderItemDto ToItemDto(OrderItemDataModel row)
    {
        decimal subtotal = row.UnitPrice * row.Quantity;
        OrderItemDto dto =
            new(row.ProductId, row.Quantity, row.UnitPrice, subtotal);
        return dto;
    }

    private static OrderSummaryDto ToSummaryDto(OrderSummaryRow row)
    {
        string id = FormatId(row.Id);
        OrderSummaryDto dto = new(
            id,
            row.CustomerId,
            row.Status,
            row.TotalAmount,
            row.CreatedAt,
            row.ItemCount);
        return dto;
    }

    // 10001 → ORD-10001, by the same rule as the domain.
    private static string FormatId(long number)
    {
        OrderId id = OrderId.FromNumber(number);
        string formatted = id.ToString();
        return formatted;
    }

    // What the page's SQL returns, before the id gets its prefix.
    private sealed record OrderSummaryRow(
        long Id,
        string CustomerId,
        string Status,
        decimal TotalAmount,
        DateTimeOffset CreatedAt,
        int ItemCount);
}
