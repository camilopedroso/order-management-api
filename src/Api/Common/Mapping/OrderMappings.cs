using OrderManagement.Application.Common.Paging;
using OrderManagement.Application.Orders;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Orders;

namespace OrderManagement.Api.Common.Mapping;

/// <summary>
///     Converts the Application's read models into the public contracts.
/// </summary>
/// <remarks>
///     Why two models: the contract is a promise to the clients, and the
///     DTO is internal. Kept apart, the Application can change without
///     breaking a client, and a contract change is a visible, deliberate
///     act.
/// </remarks>
internal static class OrderMappings
{
    public static OrderResponse ToResponse(this OrderDto order)
    {
        List<OrderItemResponse> orderItems =
            [.. order.Items.Select(ToResponse)];
        DateTime createdAt = order.CreatedAt.UtcDateTime;

        OrderResponse response = new(
            order.Id,
            order.CustomerId,
            order.Status,
            order.TotalAmount,
            createdAt,
            orderItems);
        return response;
    }

    public static PagedResponse<OrderSummaryResponse> ToResponse(
        this PagedResult<OrderSummaryDto> page)
    {
        List<OrderSummaryResponse> items =
            [.. page.Items.Select(ToResponse)];

        PagedResponse<OrderSummaryResponse> response = new(
            items,
            page.Page,
            page.PageSize,
            page.TotalCount,
            page.TotalPages);
        return response;
    }

    public static CursorPagedResponse<OrderSummaryResponse> ToResponse(
        this CursorPage<OrderSummaryDto> page)
    {
        List<OrderSummaryResponse> items =
            [.. page.Items.Select(ToResponse)];

        CursorPagedResponse<OrderSummaryResponse> response =
            new(items, page.PageSize, page.NextCursor);
        return response;
    }

    private static OrderItemResponse ToResponse(OrderItemDto orderItem)
    {
        OrderItemResponse response = new(
            orderItem.ProductId,
            orderItem.Quantity,
            orderItem.UnitPrice,
            orderItem.Subtotal);
        return response;
    }

    private static OrderSummaryResponse ToResponse(OrderSummaryDto order)
    {
        DateTime createdAt = order.CreatedAt.UtcDateTime;
        OrderSummaryResponse response = new(
            order.Id,
            order.CustomerId,
            order.Status,
            order.TotalAmount,
            createdAt,
            order.ItemCount);
        return response;
    }
}
