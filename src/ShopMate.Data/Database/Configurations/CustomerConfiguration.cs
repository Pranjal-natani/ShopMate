using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Data.Identity;

namespace ShopMate.Data.Database.Configurations;

public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Customers_CreditLimit", "[CreditLimit] >= 0");
            // Deliberately no check against CreditLimit: the limit may be lowered below the balance.
            t.HasCheckConstraint("CK_Customers_OutstandingBalance", "[OutstandingBalance] >= 0");
            t.HasCheckConstraint("CK_Customers_Status", EnumCheck.In<CustomerStatus>("Status"));
        });

        builder.Property(c => c.Name).HasMaxLength(100).IsRequired();
        builder.Property(c => c.Phone).HasMaxLength(15).IsUnicode(false).IsRequired();
        builder.Property(c => c.RowVersion).IsRowVersion();

        // Not unique: several customers (for example family members) may share a phone number.
        // The index supports "search customers by contact number".
        builder.HasIndex(c => c.Phone).HasDatabaseName("IX_Customers_Phone");
        builder.HasIndex(c => c.Name).HasDatabaseName("IX_Customers_Name");

        builder.HasOne<ApplicationUser>()
            .WithOne()
            .HasForeignKey<Customer>(c => c.UserId)
            .IsRequired();
        builder.HasIndex(c => c.UserId).IsUnique().HasDatabaseName("UX_Customers_UserId");

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(c => c.CreatedByUserId);
    }
}
