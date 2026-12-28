using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopMate.Business.Entities;

namespace ShopMate.Data.Database.Configurations;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        // Sale-related notifications reference a sale; payment notifications reference a payment.
        builder.ToTable(t =>
        {
            t.HasCheckConstraint(
                "CK_Notifications_Reference",
                "([Type] IN ('SaleRecorded', 'DueSoon', 'Overdue', 'SaleCorrected') AND [CreditSaleId] IS NOT NULL AND [PaymentId] IS NULL)"
                + " OR ([Type] IN ('PaymentRecorded', 'PaymentReversed') AND [PaymentId] IS NOT NULL AND [CreditSaleId] IS NULL)");
            // ReadAt is set exactly when the notification is read.
            t.HasCheckConstraint(
                "CK_Notifications_ReadAt",
                "([IsRead] = 1 AND [ReadAt] IS NOT NULL) OR ([IsRead] = 0 AND [ReadAt] IS NULL)");
        });

        builder.Property(n => n.Message).HasMaxLength(500).IsRequired();

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(n => n.CustomerId);

        // Both foreign keys include CustomerId: a notification about a sale or payment can only be addressed to the
        // customer that sale or payment belongs to (customers can never see another customer's purchases).
        builder.HasOne<CreditSale>()
            .WithMany()
            .HasForeignKey(n => new { n.CreditSaleId, n.CustomerId })
            .HasPrincipalKey(s => new { s.Id, s.CustomerId });

        builder.HasOne<Payment>()
            .WithMany()
            .HasForeignKey(n => new { n.PaymentId, n.CustomerId })
            .HasPrincipalKey(p => new { p.Id, p.CustomerId });

        // GET /api/notifications; also covers the CustomerId foreign key.
        builder.HasIndex(n => new { n.CustomerId, n.IsRead, n.CreatedAt })
            .IsDescending(false, false, true)
            .HasDatabaseName("IX_Notifications_CustomerId_IsRead_CreatedAt");

        // At most one notification of each type per sale (SaleRecorded, DueSoon, Overdue): the background job relies
        // on this to never create a duplicate reminder, even when two runs overlap. SaleCorrected is excluded because a
        // sale may be corrected more than once (one notification per correction).
        builder.HasIndex(n => new { n.CreditSaleId, n.Type })
            .IsUnique()
            .HasFilter("[CreditSaleId] IS NOT NULL AND [Type] <> 'SaleCorrected'")
            .HasDatabaseName("UX_Notifications_CreditSaleId_Type");

        // At most one PaymentRecorded and one PaymentReversed notification per payment.
        builder.HasIndex(n => new { n.PaymentId, n.Type })
            .IsUnique()
            .HasFilter("[PaymentId] IS NOT NULL")
            .HasDatabaseName("UX_Notifications_PaymentId_Type");
    }
}
