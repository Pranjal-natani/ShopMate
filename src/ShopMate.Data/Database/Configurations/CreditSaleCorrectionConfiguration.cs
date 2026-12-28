using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using ShopMate.Business.Entities;
using ShopMate.Data.Identity;

namespace ShopMate.Data.Database.Configurations;

public class CreditSaleCorrectionConfiguration : IEntityTypeConfiguration<CreditSaleCorrection>
{
    public void Configure(EntityTypeBuilder<CreditSaleCorrection> builder)
    {
        builder.ToTable("CreditSaleCorrections", t =>
        {
            t.HasCheckConstraint("CK_CreditSaleCorrections_Reason", "LEN([Reason]) > 0");
            t.HasCheckConstraint("CK_CreditSaleCorrections_Totals", "[PreviousTotal] > 0 AND [NewTotal] > 0");
            // A correction never brings the total below what has already been paid.
            t.HasCheckConstraint("CK_CreditSaleCorrections_PaidAmount", "[PaidAmount] >= 0 AND [PaidAmount] <= [NewTotal]");
            t.HasCheckConstraint("CK_CreditSaleCorrections_PreviousItems", "ISJSON([PreviousItems]) = 1");
            t.HasCheckConstraint("CK_CreditSaleCorrections_NewItems", "ISJSON([NewItems]) = 1");
        });

        builder.Property(c => c.Reason).HasMaxLength(CreditSaleCorrection.MaxReasonLength).IsRequired();
        builder.Property(c => c.PreviousItems).IsRequired();
        builder.Property(c => c.NewItems).IsRequired();

        // CustomerId is part of the foreign key, so a correction always belongs to the sale's own customer.
        builder.HasOne(c => c.CreditSale)
            .WithMany()
            .HasForeignKey(c => new { c.CreditSaleId, c.CustomerId })
            .HasPrincipalKey(s => new { s.Id, s.CustomerId });

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(c => c.CorrectedByUserId);

        // Correction history of a sale (oldest first); also covers the sale foreign key.
        builder.HasIndex(c => new { c.CreditSaleId, c.CustomerId, c.CorrectedAt, c.Id })
            .HasDatabaseName("IX_CreditSaleCorrections_CreditSaleId_CorrectedAt");
        builder.HasIndex(c => c.CorrectedByUserId).HasDatabaseName("IX_CreditSaleCorrections_CorrectedByUserId");
    }
}
