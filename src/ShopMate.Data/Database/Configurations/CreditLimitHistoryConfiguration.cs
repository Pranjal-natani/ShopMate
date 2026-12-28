using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using ShopMate.Business.Entities;
using ShopMate.Data.Identity;

namespace ShopMate.Data.Database.Configurations;

public class CreditLimitHistoryConfiguration : IEntityTypeConfiguration<CreditLimitHistory>
{
    public void Configure(EntityTypeBuilder<CreditLimitHistory> builder)
    {
        builder.ToTable("CreditLimitHistory", t =>
        {
            t.HasCheckConstraint("CK_CreditLimitHistory_NewCreditLimit", "[NewCreditLimit] >= 0");
            t.HasCheckConstraint("CK_CreditLimitHistory_PreviousCreditLimit", "[PreviousCreditLimit] IS NULL OR [PreviousCreditLimit] >= 0");
            // An entry always records an actual change.
            t.HasCheckConstraint("CK_CreditLimitHistory_Changed", "[PreviousCreditLimit] IS NULL OR [PreviousCreditLimit] <> [NewCreditLimit]");
        });

        builder.HasOne(h => h.Customer)
            .WithMany()
            .HasForeignKey(h => h.CustomerId);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(h => h.ChangedByUserId);

        // At most one first assignment (no previous limit) per customer.
        builder.HasIndex(h => h.CustomerId)
            .IsUnique()
            .HasFilter("[PreviousCreditLimit] IS NULL")
            .HasDatabaseName("UX_CreditLimitHistory_CustomerId_FirstAssignment");

        // Newest-first history per customer; also covers the CustomerId foreign key.
        builder.HasIndex(h => new { h.CustomerId, h.ChangedAt, h.Id })
            .IsDescending(false, true, true)
            .HasDatabaseName("IX_CreditLimitHistory_CustomerId_ChangedAt");
    }
}
