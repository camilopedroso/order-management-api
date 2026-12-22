using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Orders;

/// <summary>
///     The read model of one order, with its items: what the commands and the
///     queries return, so that the domain entity never leaves the
///     Application.
/// </summary>
/// <param name="Id">The id as clients see it: ORD-10001.</param>
/// <param name="CustomerId">Who placed the order.</param>
/// <param name="Status">The status's name: Pending, Confirmed...</param>
/// <param name="TotalAmount">The sum of the items' subtotals.</param>
/// <param name="CreatedAt">When the order was placed, in UTC.</param>
/// <param name="Items">One per product.</param>
public sealed record OrderDto(
    string Id,
    string CustomerId,
    string Status,
    decimal TotalAmount,
    DateTimeOffset CreatedAt,
    IReadOnlyList<OrderItemDto> Items)
{
    public static OrderDto From(Order order)
    {
        List<OrderItemDto> orderItems =
            [.. order.Items.Select(OrderItemDto.From)];
        string id = order.Id.ToString();
        string status = order.Status.ToString();

        OrderDto orderDto = new(
            id,
            order.CustomerId,
            status,
            order.TotalAmount,
            order.CreatedAt,
            orderItems);

        return orderDto;
    }
}

/// <summary>One line of an <see cref="OrderDto"/>.</summary>
public sealed record OrderItemDto(
    string ProductId,
    int Quantity,
    decimal UnitPrice,
    decimal Subtotal)
{
    public static OrderItemDto From(OrderItem orderItem)
    {
        OrderItemDto orderItemDto = new(
            orderItem.ProductId,
            orderItem.Quantity,
            orderItem.UnitPrice,
            orderItem.Subtotal);

        return orderItemDto;
    }
}
