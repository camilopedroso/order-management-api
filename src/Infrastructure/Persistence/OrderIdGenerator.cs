using Microsoft.EntityFrameworkCore;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Infrastructure.Persistence;

/// <summary>
///     The next order number, from the <c>[Sales].[OrderNumbers]</c>
///     sequence (10001, 10002...).
/// </summary>
/// <remarks>
///     Why a sequence: it is atomic, so two requests at the same instant
///     never get the same number, and it needs no insert.
///     What happens to the number of a refused order: it is lost, leaving a
///     gap. That is fine: the number identifies an order, it does not
///     count them.
/// </remarks>
internal sealed class OrderIdGenerator(OrderManagementDbContext context)
    : IOrderIdGenerator
{
    // "Value" is the column name EF expects for a query of a single scalar.
    private const string NextNumberSql =
        "SELECT NEXT VALUE FOR "
        + $"[{Schemas.Sales}].[{OrderManagementDbContext.OrderNumbersSequence}]"
        + " AS [Value]";

    public async Task<OrderId> NextAsync(CancellationToken cancellationToken)
    {
        // Why ToListAsync, and not SingleAsync: SingleAsync would wrap the
        // SQL in a subquery (SELECT TOP(2)...), and SQL Server does not
        // accept NEXT VALUE FOR inside one.
        List<long> numbers = await context.Database
            .SqlQueryRaw<long>(NextNumberSql)
            .ToListAsync(cancellationToken);
        long number = numbers.Single();

        OrderId id = OrderId.FromNumber(number);
        return id;
    }
}
