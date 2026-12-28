using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;

namespace ShopMate.Data.Database.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Products_SellingPrice", "[SellingPrice] > 0");
            t.HasCheckConstraint("CK_Products_Unit", EnumCheck.In<MeasurementUnit>("Unit"));
        });

        builder.Property(p => p.Name).HasMaxLength(100).IsRequired();

        // Holds exactly the active products: enforces unique active names and
        // covers the active catalogue query (GET /api/products).
        builder.HasIndex(p => p.Name)
            .IsUnique()
            .HasFilter("[IsActive] = 1")
            .IncludeProperties(p => new { p.Unit, p.SellingPrice })
            .HasDatabaseName("UX_Products_Name_Active");
    }
}
