using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Domain.ProductAggregate;
using OrderManagement.Infrastructure.Persistence.DataModels;

namespace OrderManagement.Infrastructure.Persistence.Configurations;

internal sealed class OrderItemConfiguration
    : IEntityTypeConfiguration<OrderItemDataModel>
{
    public void Configure(EntityTypeBuilder<OrderItemDataModel> builder)
    {
        builder.ToTable("OrderItems", Schemas.Sales, ConfigureTable);

        builder.HasKey(
            orderItem => new { orderItem.OrderId, orderItem.LineNumber });

        builder.Property(orderItem => orderItem.ProductId)
            .HasMaxLength(Product.IdMaxLength)
            .IsRequired();

        builder.Property(orderItem => orderItem.UnitPrice).HasPrecision(18, 2);

        // The domain adds up a repeated product into one line, so a product
        // appears once per order; the index makes sure of it.
        builder
            .HasIndex(
                orderItem => new { orderItem.OrderId, orderItem.ProductId })
            .IsUnique();

        // Why a foreign key: an order line can never point to a product
        // that does not exist. Restrict: a product with orders cannot be
        // deleted.
        builder.HasOne<ProductDataModel>()
            .WithMany()
            .HasForeignKey(orderItem => orderItem.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    // The database checks it too: a bug that skipped the domain still
    // cannot store an empty line.
    private static void ConfigureTable(TableBuilder<OrderItemDataModel> table)
    {
        table.HasCheckConstraint(
            "CK_OrderItems_Quantity", "[Quantity] > 0");
    }
}
