using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Domain.ProductAggregate;
using OrderManagement.Infrastructure.Persistence.DataModels;
using OrderManagement.Infrastructure.Persistence.Seed;

namespace OrderManagement.Infrastructure.Persistence.Configurations;

internal sealed class ProductConfiguration
    : IEntityTypeConfiguration<ProductDataModel>
{
    public void Configure(EntityTypeBuilder<ProductDataModel> builder)
    {
        builder.ToTable("Products", Schemas.Catalog, ConfigureTable);

        builder.HasKey(product => product.Id);

        builder.Property(product => product.Id)
            .HasMaxLength(Product.IdMaxLength)
            .ValueGeneratedNever();

        builder.Property(product => product.Name)
            .HasMaxLength(Product.NameMaxLength)
            .IsRequired();

        builder.Property(product => product.Price).HasPrecision(18, 2);

        builder.Property(product => product.RowVersion).IsRowVersion();

        // The initial catalog, created by a migration (see ProductSeed).
        IReadOnlyList<ProductDataModel> seed = ProductSeed.Products();
        builder.HasData(seed);
    }

    // The last line of defense: even a bug that skipped the domain's check
    // cannot leave the stock below zero.
    private static void ConfigureTable(TableBuilder<ProductDataModel> table)
    {
        table.HasCheckConstraint(
            "CK_Products_StockQuantity", "[StockQuantity] >= 0");
    }
}
