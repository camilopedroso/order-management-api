using System.Linq.Expressions;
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

        OrderDto orderDto = ToDto(row);
        return orderDto;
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
            .Select(ToSummaryRow)
            .ToListAsync(cancellationToken);

        List<OrderSummaryDto> items = [.. rows.Select(ToSummaryDto)];
        PagedResult<OrderSummaryDto> result =
            new(items, page, pageSize, totalCount);
        return result;
    }

    // Our suggestion for a large volume of data (PagingMode.Cursor).
    // Why it stays fast: instead of skipping rows (OFFSET), it asks the
    // index (CustomerId, CreatedAt DESC, Id DESC) for the rows after a known
    // position, so the database reads only the page, however far it is.
    public async Task<CursorPage<OrderSummaryDto>> GetCustomerPageAfterAsync(
        string customerId,
        OrderCursor? after,
        int pageSize,
        CancellationToken cancellationToken)
    {
        IQueryable<OrderDataModel> orders = context.Orders
            .AsNoTracking()
            .Where(order => order.CustomerId == customerId);

        if (after is not null)
        {
            DateTimeOffset createdAt = after.CreatedAt;
            long number = after.Number;

            // "After" in the list is older, or as old with a smaller Id.
            // Why the first comparison, which the second one seems to
            // repeat: SQL Server cannot start reading the index from an OR.
            // With <= alone, it goes straight to the position; the OR then
            // only removes the ties already read.
            orders = orders.Where(
                order => order.CreatedAt <= createdAt
                    && (order.CreatedAt < createdAt || order.Id < number));
        }

        // One more than the page: if it comes, there is a next page.
        // That replaces the COUNT.
        List<OrderSummaryRow> rows = await orders
            .OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.Id)
            .Take(pageSize + 1)
            .Select(ToSummaryRow)
            .ToListAsync(cancellationToken);

        List<OrderSummaryRow> pageRows = [.. rows.Take(pageSize)];
        string? nextCursor = null;
        if (rows.Count > pageSize)
        {
            OrderSummaryRow last = pageRows[^1];
            OrderCursor position = new(last.CreatedAt, last.Id);
            nextCursor = position.Encode();
        }

        List<OrderSummaryDto> items = [.. pageRows.Select(ToSummaryDto)];
        CursorPage<OrderSummaryDto> page = new(items, pageSize, nextCursor);
        return page;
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

        OrderDto orderDto = ToDto(row);
        IdempotentOrder found = new(orderDto, row.RequestHash);
        return found;
    }

    // An expression, and not a method: EF Core translates it to SQL, so only
    // these columns are read. Shared by the two ways of paging.
    private static readonly Expression<Func<OrderDataModel, OrderSummaryRow>>
        ToSummaryRow = order => new OrderSummaryRow(
            order.Id,
            order.CustomerId,
            order.Status,
            order.TotalAmount,
            order.CreatedAt,
            order.Items.Count);

    private static OrderDto ToDto(OrderDataModel row)
    {
        List<OrderItemDto> orderItems =
        [
            .. row.Items
                .OrderBy(orderItem => orderItem.LineNumber)
                .Select(ToItemDto)
        ];
        string id = FormatId(row.Id);

        OrderDto orderDto = new(
            id,
            row.CustomerId,
            row.Status,
            row.TotalAmount,
            row.CreatedAt,
            orderItems);
        return orderDto;
    }

    // The same rule as OrderItem.Subtotal.
    private static OrderItemDto ToItemDto(OrderItemDataModel row)
    {
        decimal subtotal = row.UnitPrice * row.Quantity;
        OrderItemDto orderItemDto =
            new(row.ProductId, row.Quantity, row.UnitPrice, subtotal);
        return orderItemDto;
    }

    private static OrderSummaryDto ToSummaryDto(OrderSummaryRow row)
    {
        string id = FormatId(row.Id);
        OrderSummaryDto orderSummaryDto = new(
            id,
            row.CustomerId,
            row.Status,
            row.TotalAmount,
            row.CreatedAt,
            row.ItemCount);
        return orderSummaryDto;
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
