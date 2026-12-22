using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Application.Common.Idempotency;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Infrastructure.Persistence.DataModels;

namespace OrderManagement.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration
    : IEntityTypeConfiguration<OrderDataModel>
{
    // The longest status name (PaymentRejected) with room to spare.
    internal const int StatusMaxLength = 20;

    public void Configure(EntityTypeBuilder<OrderDataModel> builder)
    {
        builder.ToTable("Orders", Schemas.Sales);

        // The number comes from the sequence, taken by the application
        // before the insert (OrderIdGenerator); the column generates
        // nothing. Clustered: the numbers grow, so new rows go to the end.
        builder.HasKey(order => order.Id);
        builder.Property(order => order.Id).ValueGeneratedNever();

        builder.Property(order => order.CustomerId)
            .HasMaxLength(Order.CustomerIdMaxLength)
            .IsRequired();

        // Stored by name, so the table reads on its own and reordering the
        // enum never changes the status of an order in silence.
        builder.Property(order => order.Status)
            .HasMaxLength(StatusMaxLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(order => order.TotalAmount).HasPrecision(18, 2);

        builder.Property(order => order.IdempotencyKey)
            .HasMaxLength(IdempotencyKey.MaxLength)
            .IsRequired();

        // A SHA-256 in hex: always 64 ASCII characters.
        builder.Property(order => order.RequestHash)
            .HasMaxLength(IdempotencyKey.RequestHashLength)
            .IsFixedLength()
            .IsUnicode(false)
            .IsRequired();

        builder.Property(order => order.RowVersion).IsRowVersion();

        // Why unique: it is what stops a duplicate order. Two identical
        // requests at the same instant both pass the lookup of the handler;
        // this index lets only one of them be saved.
        // Why per customer: two customers may happen to use the same key.
        builder
            .HasIndex(order => new { order.CustomerId, order.IdempotencyKey })
            .IsUnique();

        // For GET /api/orders?customerId=: a customer's orders, newest
        // first, read from the index in the order of the page. The Id
        // breaks ties between orders created at the same instant.
        builder
            .HasIndex(order => new
            {
                order.CustomerId,
                order.CreatedAt,
                order.Id
            })
            .IsDescending(false, true, true);

        // For the payment deadline's query, "the late orders": only the
        // Pending ones enter the index, so it stays small however many
        // orders there are.
        builder
            .HasIndex(order => order.CreatedAt, "IX_Orders_Pending")
            .HasFilter("[Status] = 'Pending'");

        builder.HasMany(order => order.Items)
            .WithOne()
            .HasForeignKey(orderItem => orderItem.OrderId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
