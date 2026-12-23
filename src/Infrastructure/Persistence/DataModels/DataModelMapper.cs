using OrderManagement.Application.Common.Idempotency;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Infrastructure.Persistence.DataModels;

/// <summary>
///     Converts the aggregates into the data models that are stored, and
///     back. It is the only place that knows both shapes.
/// </summary>
/// <remarks>
///     Where it is used: by the repositories (row → aggregate, on load) and
///     by the <c>UnitOfWork</c> (aggregate → row, on save).
/// </remarks>
internal static class DataModelMapper
{
    /// <summary>The rows of a new order: the order and its lines.</summary>
    public static OrderDataModel ToDataModel(Order order, IdempotencyKey key)
    {
        long number = order.Id.Number;
        List<OrderItemDataModel> orderItems = [];
        int lineNumber = 0;
        foreach (OrderItem orderItem in order.Items)
        {
            lineNumber++;
            OrderItemDataModel itemRow = new()
            {
                OrderId = number,
                LineNumber = lineNumber,
                ProductId = orderItem.ProductId,
                Quantity = orderItem.Quantity,
                UnitPrice = orderItem.UnitPrice
            };
            orderItems.Add(itemRow);
        }

        string status = order.Status.ToString();
        OrderDataModel row = new()
        {
            Id = number,
            CustomerId = order.CustomerId,
            Status = status,
            TotalAmount = order.TotalAmount,
            CreatedAt = order.CreatedAt,
            IdempotencyKey = key.Key,
            RequestHash = key.RequestHash,
            Items = orderItems
        };

        return row;
    }

    /// <summary>
    ///     Rebuilds the stored <see cref="Order"/>, without raising events
    ///     (<see cref="Order.Restore"/>).
    /// </summary>
    /// <remarks>
    ///     What happens if a row is invalid (an unknown status, for example):
    ///     it throws, and the request becomes a 500. Only valid orders are
    ///     stored, so it means a bug or a manual change in the database.
    /// </remarks>
    public static Order ToAggregate(OrderDataModel row)
    {
        List<OrderItem> orderItems =
        [
            .. row.Items
                .OrderBy(orderItem => orderItem.LineNumber)
                .Select(ToOrderItem)
        ];
        OrderId id = OrderId.FromNumber(row.Id);
        OrderStatus status = Enum.Parse<OrderStatus>(row.Status);

        Order order = Order.Restore(
            id, row.CustomerId, status, row.CreatedAt, orderItems);
        return order;
    }

    /// <summary>
    ///     Copies to the stored row what may have changed in a loaded order.
    /// </summary>
    /// <remarks>
    ///     Why only the status: after <c>Order.Place</c>, the items, the
    ///     total and the customer never change; every later step of the
    ///     saga (confirm, reject, ship, cancel) changes the status alone.
    ///     What EF does with it: it compares with the value it read, and
    ///     updates the column only if it changed.
    /// </remarks>
    public static void CopyStatusToRow(Order order, OrderDataModel row)
    {
        string status = order.Status.ToString();
        row.Status = status;
    }

    /// <summary>A product's row; the tests use it to add products.</summary>
    public static ProductDataModel ToDataModel(Product product)
    {
        ProductDataModel row = new()
        {
            Id = product.Id,
            Name = product.Name,
            Price = product.Price,
            StockQuantity = product.StockQuantity
        };

        return row;
    }

    public static Product ToAggregate(ProductDataModel row)
    {
        Product product = Product.Restore(
            row.Id, row.Name, row.Price, row.StockQuantity);
        return product;
    }

    private static OrderItem ToOrderItem(OrderItemDataModel row)
    {
        OrderItem orderItem = OrderItem.Restore(
            row.ProductId, row.Quantity, row.UnitPrice);
        return orderItem;
    }
}
