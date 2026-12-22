using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Infrastructure.Outbox;

namespace OrderManagement.Infrastructure.Persistence.Configurations;

internal sealed class OutboxMessageConfiguration
    : IEntityTypeConfiguration<OutboxMessage>
{
    // The longest message name, with room to spare.
    internal const int TypeMaxLength = 100;

    // Room for ORD- followed by any bigint.
    internal const int OrderIdMaxLength = 32;

    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages", Schemas.Messaging);

        // Why not clustered: SQL Server sorts a uniqueidentifier by its
        // last bytes, so even a version 7 Guid would land in the middle of
        // the table and split pages. The rows are clustered by time instead.
        builder.HasKey(message => message.Id).IsClustered(false);
        builder.Property(message => message.Id).ValueGeneratedNever();
        // Named, like the next one: two unnamed indexes on the same column
        // would be taken by EF as a single index.
        builder
            .HasIndex(message => message.OccurredAt, "IX_OutboxMessages_Time")
            .IsClustered();

        builder.Property(message => message.Type)
            .HasMaxLength(TypeMaxLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(message => message.OrderId)
            .HasMaxLength(OrderIdMaxLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(message => message.Content).IsRequired();

        // For the relay's query, "the oldest pending messages": only the
        // pending rows enter the index, so it stays small however many
        // messages were already published.
        builder
            .HasIndex(
                message => message.OccurredAt, "IX_OutboxMessages_Pending")
            .HasFilter("[ProcessedAt] IS NULL");

        // For the other half of the same query, "does this order have an
        // earlier pending message?". Only the pending rows here too.
        builder
            .HasIndex(
                message => new { message.OrderId, message.OccurredAt },
                "IX_OutboxMessages_PendingByOrder")
            .HasFilter("[ProcessedAt] IS NULL");
    }
}
