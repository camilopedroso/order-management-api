using Microsoft.EntityFrameworkCore;
using OrderManagement.Infrastructure.Messaging.Inbox;
using OrderManagement.Infrastructure.Outbox;
using OrderManagement.Infrastructure.Persistence.DataModels;

namespace OrderManagement.Infrastructure.Persistence;

/// <summary>
///     The EF Core context of the orders database: the data models, never
///     the aggregates.
/// </summary>
/// <remarks>
///     Why the domain is not mapped: EF would need setters, parameterless
///     constructors and navigation properties in the aggregates. The data
///     models take that weight, and the <see cref="DataModelMapper"/>
///     converts between the two.
///     Where the tables are described: one
///     <c>IEntityTypeConfiguration</c> per table, in Configurations.
/// </remarks>
public sealed class OrderManagementDbContext(
    DbContextOptions<OrderManagementDbContext> options) : DbContext(options)
{
    /// <summary>
    ///     The sequence of order numbers. It starts at 10001, the first id
    ///     of the assessment's example (ORD-10001).
    /// </summary>
    internal const string OrderNumbersSequence = "OrderNumbers";

    internal const long FirstOrderNumber = 10001;

    internal DbSet<OrderDataModel> Orders => Set<OrderDataModel>();

    internal DbSet<ProductDataModel> Products => Set<ProductDataModel>();

    internal DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    internal DbSet<ProcessedMessage> ProcessedMessages =>
        Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Why a sequence, and not an IDENTITY column: the number is needed
        // before the order exists (Order.Place takes it), and a sequence
        // hands out the next one without inserting anything.
        modelBuilder
            .HasSequence<long>(OrderNumbersSequence, Schemas.Sales)
            .StartsAt(FirstOrderNumber)
            .IncrementsBy(1);

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(OrderManagementDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
