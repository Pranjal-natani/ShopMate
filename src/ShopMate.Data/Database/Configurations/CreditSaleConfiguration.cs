using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopMate.Business.Entities;
using ShopMate.Data.Identity;

namespace ShopMate.Data.Database.Configurations;

public class CreditSaleConfiguration : IEntityTypeConfiguration<CreditSale>
{
    public void Configure(EntityTypeBuilder<CreditSale> builder)
    {
        builder.ToTable(t =>
        {
            // Fixed 7-day credit period, enforced for every row, including direct SQL changes.
            t.HasCheckConstraint(
                "CK_CreditSales_DueDate",
                $"[DueDate] = DATEADD(day, {CreditSale.CreditPeriodDays}, [SaleDate])");
            t.HasCheckConstraint("CK_CreditSales_TotalAmount", "[TotalAmount] > 0");
            t.HasCheckConstraint("CK_CreditSales_PaidAmount", "[PaidAmount] >= 0 AND [PaidAmount] <= [TotalAmount]");
            t.HasCheckConstraint(
                "CK_CreditSales_Status",
                "([Status] = 'Unpaid' AND [PaidAmount] = 0)"
                + " OR ([Status] = 'PartiallyPaid' AND [PaidAmount] > 0 AND [PaidAmount] < [TotalAmount])"
                + " OR ([Status] = 'Paid' AND [PaidAmount] = [TotalAmount])");
        });

        builder.Property(s => s.OutstandingAmount)
            .HasComputedColumnSql("[TotalAmount] - [PaidAmount]", stored: true);

        // Counts corrections; existing rows start at 0. CorrectionCount and PaidAmount are concurrency tokens: every
        // UPDATE of a sale (payment allocation, reversal or correction) checks both, so a correction prepared before a
        // payment or reversal of the same sale committed (or the other way round) fails with a conflict (409) instead
        // of being saved on top of the other change.
        builder.Property(s => s.CorrectionCount).HasDefaultValue(0).IsConcurrencyToken();
        builder.Property(s => s.PaidAmount).IsConcurrencyToken();
        builder.ToTable(t => t.HasCheckConstraint("CK_CreditSales_CorrectionCount", "[CorrectionCount] >= 0"));

        IdempotencyConfiguration.Configure(builder, "CreditSales", s => s.IdempotencyKey, s => s.IdempotencyRequestHash);

        // Target of the composite foreign key from PaymentAllocation (same-customer rule).
        builder.HasAlternateKey(s => new { s.Id, s.CustomerId }).HasName("AK_CreditSales_Id_CustomerId");

        builder.HasOne(s => s.Customer)
            .WithMany(c => c.Sales)
            .HasForeignKey(s => s.CustomerId);

        builder.HasMany(s => s.Items)
            .WithOne(i => i.CreditSale)
            .HasForeignKey(i => i.CreditSaleId);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(s => s.CreatedByUserId);

        // Ledger, dues list and FIFO order per customer; also covers the CustomerId foreign key.
        builder.HasIndex(s => new { s.CustomerId, s.SaleDate, s.Id })
            .HasDatabaseName("IX_CreditSales_CustomerId_SaleDate");

        // Background due-soon / overdue scan over unpaid sales only.
        builder.HasIndex(s => s.DueDate)
            .HasFilter("[Status] <> 'Paid'")
            .IncludeProperties(s => s.CustomerId)
            .HasDatabaseName("IX_CreditSales_Open_DueDate");

        // Sales reports by period.
        builder.HasIndex(s => s.SaleDate).HasDatabaseName("IX_CreditSales_SaleDate");
    }
}
