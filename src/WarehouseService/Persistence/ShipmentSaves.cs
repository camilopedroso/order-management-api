using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace OrderManagement.WarehouseService.Persistence;

/// <summary>
///     Saves a new shipment, turning a lost race into a retry.
/// </summary>
/// <remarks>
///     The race: <c>order.confirmed</c> and <c>order.cancelled</c> of the
///     same order come through two queues and may both insert a shipment
///     at once. The unique index on OrderId refuses the second insert.
///     Why not let the host see the unique violation: it would take it for
///     a duplicate delivery and drop the message. A dropped cancel would
///     let the goods leave for a cancelled order.
///     What happens instead: <see cref="ShipmentConflictException"/> is not
///     a unique violation, so the host retries the message; the next try
///     finds the other shipment and acts on it.
/// </remarks>
internal static class ShipmentSaves
{
    public static async Task SaveNewShipmentAsync(
        this WarehouseDbContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException sqlException
                && SqlServerErrors.IsUniqueViolation(sqlException))
        {
            throw new ShipmentConflictException(
                "Another message saved a shipment for the same order first; "
                    + "this one will be tried again.",
                exception);
        }
    }
}

/// <summary>
///     Another message saved a shipment for the same order first.
/// </summary>
internal sealed class ShipmentConflictException(
    string message,
    Exception innerException) : Exception(message, innerException);
