using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopMate.Business.Entities;
using ShopMate.Data.Identity;

namespace ShopMate.Data.Database.Configurations;

public class ShopConfiguration : IEntityTypeConfiguration<Shop>
{
    public void Configure(EntityTypeBuilder<Shop> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("CK_Shops_SingletonKey", "[SingletonKey] = 1"));

        builder.Property(s => s.Name).HasMaxLength(100).IsRequired();
        builder.Property(s => s.Address).HasMaxLength(250);
        builder.Property(s => s.Phone).HasMaxLength(15).IsUnicode(false);

        // Together with the CHECK constraint: at most one shop row can ever exist.
        builder.HasIndex(s => s.SingletonKey).IsUnique().HasDatabaseName("UX_Shops_SingletonKey");

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(s => s.CreatedByUserId);

        // Set exactly once (UPDATE ... WHERE ShopkeeperUserId IS NULL): a second, simultaneous initial-Shopkeeper
        // creation fails with a concurrency conflict and its account is rolled back with it.
        builder.Property(s => s.ShopkeeperUserId).IsConcurrencyToken();
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(s => s.ShopkeeperUserId);
    }
}
