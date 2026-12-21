namespace OrderManagement.WarehouseService.Persistence;

/// <summary>
///     The database schemas, as in the other services: every table names
///     its schema in its own configuration, and nothing goes to <c>dbo</c>.
/// </summary>
internal static class Schemas
{
    /// <summary>The shipments.</summary>
    public const string Shipping = "Shipping";

    /// <summary>The messaging tables: the outbox and the inbox.</summary>
    public const string Messaging = "Messaging";
}
