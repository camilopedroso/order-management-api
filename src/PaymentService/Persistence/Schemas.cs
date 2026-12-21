namespace OrderManagement.PaymentService.Persistence;

/// <summary>
///     The database schemas, as in the orders service: every table names
///     its schema in its own configuration, and nothing goes to <c>dbo</c>.
/// </summary>
internal static class Schemas
{
    /// <summary>The payments.</summary>
    public const string Payments = "Payments";

    /// <summary>The messaging tables: the outbox and the inbox.</summary>
    public const string Messaging = "Messaging";
}
