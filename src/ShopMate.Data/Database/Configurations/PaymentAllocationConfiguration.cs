using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopMate.Business.Entities;

namespace ShopMate.Data.Database.Configurations;

public class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("CK_PaymentAllocations_Amount", "[Amount] > 0"));

        // Both foreign keys include CustomerId, so the payment and the sale must belong to the same customer.
        builder.HasOne(a => a.Payment)
            .WithMany(p => p.Allocations)
            .HasForeignKey(a => new { a.PaymentId, a.CustomerId })
            .HasPrincipalKey(p => new { p.Id, p.CustomerId });

        builder.HasOne(a => a.CreditSale)
            .WithMany(s => s.Allocations)
            .HasForeignKey(a => new { a.CreditSaleId, a.CustomerId })
            .HasPrincipalKey(s => new { s.Id, s.CustomerId });

        // One allocation per payment and sale (CustomerId follows from PaymentId); covers the payment foreign key.
        builder.HasIndex(a => new { a.PaymentId, a.CustomerId, a.CreditSaleId })
            .IsUnique()
            .HasDatabaseName("UX_PaymentAllocations_PaymentId_CustomerId_CreditSaleId");

        // Allocations of a sale; covers the sale foreign key.
        builder.HasIndex(a => new { a.CreditSaleId, a.CustomerId })
            .HasDatabaseName("IX_PaymentAllocations_CreditSaleId_CustomerId");
    }
}
