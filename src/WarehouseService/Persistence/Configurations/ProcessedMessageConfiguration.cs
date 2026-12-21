using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.WarehouseService.Messaging.Inbox;

namespace OrderManagement.WarehouseService.Persistence.Configurations;

internal sealed class ProcessedMessageConfiguration
    : IEntityTypeConfiguration<ProcessedMessage>
{
    // The longest queue name, with room to spare.
    internal const int ConsumerMaxLength = 100;

    public void Configure(EntityTypeBuilder<ProcessedMessage> builder)
    {
        builder.ToTable("ProcessedMessages", Schemas.Messaging);

        // The key is also the guard against two deliveries processed at
        // the same time: the second insert violates it, and its transaction
        // (with the change it made) is rolled back.
        // Not clustered, for the same reason as the outbox's key: a Guid
        // would land in the middle of the table.
        builder
            .HasKey(message => new { message.MessageId, message.Consumer })
            .IsClustered(false);

        builder.Property(message => message.Consumer)
            .HasMaxLength(ConsumerMaxLength)
            .IsUnicode(false);

        builder.HasIndex(message => message.ProcessedAt).IsClustered();
    }
}
