using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopMate.Business.Entities;

namespace ShopMate.Data.Database.Configurations;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        // Sale-related notifications reference a sale; payment notifications reference a payment.
        builder.ToTable(t => t.HasCheckConstraint(
            "CK_Notifications_Reference",
            "([Type] IN ('SaleRecorded', 'DueSoon', 'Overdue') AND [CreditSaleId] IS NOT NULL AND [PaymentId] IS NULL)"
            + " OR ([Type] = 'PaymentRecorded' AND [PaymentId] IS NOT NULL AND [CreditSaleId] IS NULL)"));

        builder.Property(n => n.Message).HasMaxLength(500).IsRequired();

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(n => n.CustomerId);

        builder.HasOne<CreditSale>()
            .WithMany()
            .HasForeignKey(n => n.CreditSaleId);

        builder.HasOne<Payment>()
            .WithMany()
            .HasForeignKey(n => n.PaymentId);

        // GET /api/notifications; also covers the CustomerId foreign key.
        builder.HasIndex(n => new { n.CustomerId, n.IsRead, n.CreatedAt })
            .IsDescending(false, false, true)
            .HasDatabaseName("IX_Notifications_CustomerId_IsRead_CreatedAt");

        // The background job creates at most one DueSoon and one Overdue reminder per sale.
        builder.HasIndex(n => new { n.CreditSaleId, n.Type })
            .IsUnique()
            .HasFilter("[Type] IN ('DueSoon', 'Overdue')")
            .HasDatabaseName("UX_Notifications_CreditSaleId_Type_Reminders");
    }
}
