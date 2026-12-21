using Microsoft.EntityFrameworkCore;
using OrderManagement.WarehouseService.Messaging.Inbox;
using OrderManagement.WarehouseService.Outbox;
using OrderManagement.WarehouseService.Shipments;

namespace OrderManagement.WarehouseService.Persistence;

/// <summary>
///     The EF Core context of the warehouse database.
/// </summary>
/// <remarks>
///     Why a database of its own: each service owns its data. What the
///     warehouse needs from the orders service comes in a message.
///     Where the tables are described: one
///     <c>IEntityTypeConfiguration</c> per table, in Configurations.
/// </remarks>
internal sealed class WarehouseDbContext(
    DbContextOptions<WarehouseDbContext> options) : DbContext(options)
{
    public DbSet<Shipment> Shipments => Set<Shipment>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<ProcessedMessage> ProcessedMessages =>
        Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(WarehouseDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
