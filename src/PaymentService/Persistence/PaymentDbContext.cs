using Microsoft.EntityFrameworkCore;
using OrderManagement.PaymentService.Messaging.Inbox;
using OrderManagement.PaymentService.Outbox;
using OrderManagement.PaymentService.Payments;

namespace OrderManagement.PaymentService.Persistence;

/// <summary>
///     The EF Core context of the payments database.
/// </summary>
/// <remarks>
///     Why a database of its own: each service owns its data. The orders
///     service never reads a payment, and this one never reads an order:
///     what one needs from the other comes in a message.
///     Where the tables are described: one
///     <c>IEntityTypeConfiguration</c> per table, in Configurations.
/// </remarks>
internal sealed class PaymentDbContext(
    DbContextOptions<PaymentDbContext> options) : DbContext(options)
{
    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<ProcessedMessage> ProcessedMessages =>
        Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(PaymentDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
