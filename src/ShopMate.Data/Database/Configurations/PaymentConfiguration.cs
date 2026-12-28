using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Data.Identity;

namespace ShopMate.Data.Database.Configurations;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Payments_Amount", "[Amount] > 0");
            t.HasCheckConstraint("CK_Payments_Method", EnumCheck.In<PaymentMethod>("Method"));
            // A reversal is recorded completely (when, by whom and why) or not at all.
            t.HasCheckConstraint(
                "CK_Payments_Reversal",
                "([ReversedAt] IS NULL AND [ReversedByUserId] IS NULL AND [ReversalReason] IS NULL)"
                + " OR ([ReversedAt] IS NOT NULL AND [ReversedByUserId] IS NOT NULL AND LEN([ReversalReason]) > 0)");
        });

        builder.Property(p => p.ReversalReason).HasMaxLength(Payment.MaxReasonLength);

        // Two simultaneous reversals of the same payment: the second UPDATE finds ReversedAt changed and fails.
        builder.Property(p => p.ReversedAt).IsConcurrencyToken();

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(p => p.ReversedByUserId);
        builder.HasIndex(p => p.ReversedByUserId).HasDatabaseName("IX_Payments_ReversedByUserId");

        IdempotencyConfiguration.Configure(builder, "Payments", p => p.IdempotencyKey, p => p.IdempotencyRequestHash);

        // Target of the composite foreign key from PaymentAllocation (same-customer rule).
        builder.HasAlternateKey(p => new { p.Id, p.CustomerId }).HasName("AK_Payments_Id_CustomerId");

        builder.HasOne(p => p.Customer)
            .WithMany(c => c.Payments)
            .HasForeignKey(p => p.CustomerId);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(p => p.RecordedByUserId);

        // Payment reports by period.
        builder.HasIndex(p => p.PaymentDate).HasDatabaseName("IX_Payments_PaymentDate");

        // Customer ledger (payments in PaymentDate, Id order); also covers the CustomerId foreign key.
        builder.HasIndex(p => new { p.CustomerId, p.PaymentDate, p.Id }).HasDatabaseName("IX_Payments_CustomerId_PaymentDate");
    }
}
