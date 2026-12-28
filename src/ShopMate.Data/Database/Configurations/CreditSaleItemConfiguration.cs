using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;

namespace ShopMate.Data.Database.Configurations;

public class CreditSaleItemConfiguration : IEntityTypeConfiguration<CreditSaleItem>
{
    public void Configure(EntityTypeBuilder<CreditSaleItem> builder)
    {
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_CreditSaleItems_Quantity", "[Quantity] > 0");
            t.HasCheckConstraint("CK_CreditSaleItems_UnitPrice", "[UnitPrice] > 0");
            // Same rounding as CreditSaleItem.CalculateLineTotal (2 decimals, midpoint away from zero).
            t.HasCheckConstraint("CK_CreditSaleItems_LineTotal", "[LineTotal] = ROUND([Quantity] * [UnitPrice], 2)");
            t.HasCheckConstraint(
                "CK_CreditSaleItems_WholeUnits",
                "[Unit] NOT IN ('Piece', 'Packet') OR [Quantity] = FLOOR([Quantity])");
            // Without this, an unknown unit would also pass the whole-units check above.
            t.HasCheckConstraint("CK_CreditSaleItems_Unit", EnumCheck.In<MeasurementUnit>("Unit"));
        });

        builder.Property(i => i.ProductName).HasMaxLength(100).IsRequired();
        builder.Property(i => i.Quantity).HasPrecision(18, 3);

        builder.HasOne(i => i.Product)
            .WithMany()
            .HasForeignKey(i => i.ProductId);

        // A product may appear only once per sale; also covers the CreditSaleId foreign key.
        builder.HasIndex(i => new { i.CreditSaleId, i.ProductId })
            .IsUnique()
            .HasDatabaseName("UX_CreditSaleItems_CreditSaleId_ProductId");
    }
}
