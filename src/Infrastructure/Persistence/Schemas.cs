namespace OrderManagement.Infrastructure.Persistence;

/// <summary>
///     The database schemas. Every table names its schema in its own
///     configuration (<c>ToTable(name, schema)</c>); nothing goes to
///     <c>dbo</c>, which keeps only EF's <c>__EFMigrationsHistory</c>.
/// </summary>
/// <remarks>
///     Why schemas: they group the tables by subject, so a reader of the
///     database sees at once what belongs to the orders, to the catalog and
///     to the messaging.
/// </remarks>
internal static class Schemas
{
    /// <summary>The orders and their items.</summary>
    public const string Sales = "Sales";

    /// <summary>The products, with their prices and stock.</summary>
    public const string Catalog = "Catalog";

    /// <summary>
    ///     The messaging tables: the outbox and, later, the inbox.
    /// </summary>
    public const string Messaging = "Messaging";
}
