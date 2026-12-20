using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopMate.Business.Entities;
using ShopMate.Data.Identity;

namespace ShopMate.Data.Database.Configurations;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("CK_Payments_Amount", "[Amount] > 0"));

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
    }
}
