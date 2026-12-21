using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.PaymentService.Payments;

namespace OrderManagement.PaymentService.Persistence.Configurations;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    // The longest status name, with room to spare.
    internal const int StatusMaxLength = 20;

    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments", Schemas.Payments, ConfigureTable);

        // Not clustered, for the same reason as the outbox's key: a Guid
        // would land in the middle of the table. The rows are clustered by
        // time instead.
        builder.HasKey(payment => payment.Id).IsClustered(false);
        builder.Property(payment => payment.Id).ValueGeneratedNever();
        builder.HasIndex(payment => payment.ProcessedAt).IsClustered();

        // One payment per order: the last guard against charging twice.
        builder.HasIndex(payment => payment.OrderId).IsUnique();

        builder.Property(payment => payment.OrderId)
            .HasMaxLength(Payment.OrderIdMaxLength)
            .IsUnicode(false);

        builder.Property(payment => payment.CustomerId)
            .HasMaxLength(Payment.CustomerIdMaxLength);

        // The same precision as the orders' totals.
        builder.Property(payment => payment.Amount).HasPrecision(18, 2);

        // As text: a reader of the table sees "Rejected", not 1.
        builder.Property(payment => payment.Status)
            .HasConversion<string>()
            .HasMaxLength(StatusMaxLength)
            .IsUnicode(false);

        builder.Property(payment => payment.Reason)
            .HasMaxLength(Payment.ReasonMaxLength);
    }

    // The rules the database itself enforces, whatever writes to it.
    private static void ConfigureTable(TableBuilder<Payment> table)
    {
        table.HasCheckConstraint(
            "CK_Payments_Amount_Positive", "[Amount] > 0");

        // A rejection always says why; an approval has nothing to say.
        table.HasCheckConstraint(
            "CK_Payments_Reason",
            "([Status] = 'Rejected' AND [Reason] IS NOT NULL) "
                + "OR ([Status] = 'Approved' AND [Reason] IS NULL)");
    }
}
