using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.WarehouseService.Shipments;

namespace OrderManagement.WarehouseService.Persistence.Configurations;

internal sealed class ShipmentConfiguration
    : IEntityTypeConfiguration<Shipment>
{
    // The longest status name, with room to spare.
    internal const int StatusMaxLength = 20;

    public void Configure(EntityTypeBuilder<Shipment> builder)
    {
        builder.ToTable("Shipments", Schemas.Shipping, ConfigureTable);

        // Not clustered: a Guid would land in the middle of the table. The
        // rows are clustered by time instead.
        builder.HasKey(shipment => shipment.Id).IsClustered(false);
        builder.Property(shipment => shipment.Id).ValueGeneratedNever();
        builder.HasIndex(shipment => shipment.CreatedAt).IsClustered();

        // One shipment per order: a second confirmation prepares nothing.
        builder.HasIndex(shipment => shipment.OrderId).IsUnique();

        builder.Property(shipment => shipment.OrderId)
            .HasMaxLength(Shipment.OrderIdMaxLength)
            .IsUnicode(false);

        // As text: a reader of the table sees "Preparing", not 0.
        builder.Property(shipment => shipment.Status)
            .HasConversion<string>()
            .HasMaxLength(StatusMaxLength)
            .IsUnicode(false);

        builder.Property(shipment => shipment.RowVersion).IsRowVersion();

        // For the dispatcher's query, "the ready shipments": only the ones
        // being prepared enter the index, so it stays small however many
        // were shipped.
        builder
            .HasIndex(shipment => shipment.ReadyAt, "IX_Shipments_Preparing")
            .HasFilter("[Status] = 'Preparing'");
    }

    // The rules the database itself enforces, whatever writes to it: each
    // status has exactly the dates of its own moves.
    private static void ConfigureTable(TableBuilder<Shipment> table)
    {
        table.HasCheckConstraint(
            "CK_Shipments_Status_Dates",
            "([Status] = 'Preparing' AND [ReadyAt] IS NOT NULL "
                + "AND [ShippedAt] IS NULL AND [CancelledAt] IS NULL) "
                + "OR ([Status] = 'Shipped' AND [ReadyAt] IS NOT NULL "
                + "AND [ShippedAt] IS NOT NULL AND [CancelledAt] IS NULL) "
                + "OR ([Status] = 'Cancelled' AND [ShippedAt] IS NULL "
                + "AND [CancelledAt] IS NOT NULL)");
    }
}
