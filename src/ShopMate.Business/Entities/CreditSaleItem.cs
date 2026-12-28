using ShopMate.Business.Enums;

namespace ShopMate.Business.Entities;

/// <summary>
/// One product line of a credit sale. Name, unit and price are copied from the product at the time of
/// sale, so later product changes do not alter historical sales.
/// </summary>
public class CreditSaleItem
{
    public int Id { get; set; }

    public int CreditSaleId { get; set; }

    public int ProductId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    public MeasurementUnit Unit { get; set; }

    public decimal UnitPrice { get; set; }

    /// <summary>Up to 3 decimal places (for example 1.250 kg). Whole numbers only for Piece and Packet.</summary>
    public decimal Quantity { get; set; }

    /// <summary>Quantity x UnitPrice rounded to 2 decimals, see <see cref="CalculateLineTotal"/>.</summary>
    public decimal LineTotal { get; set; }

    public CreditSale CreditSale { get; set; } = null!;

    public Product Product { get; set; } = null!;

    /// <summary>
    /// Copies the product's current name, unit and price (from the database, never from the client)
    /// and calculates the line total.
    /// </summary>
    public static CreditSaleItem FromProduct(Product product, decimal quantity)
    {
        return new CreditSaleItem
        {
            ProductId = product.Id,
            ProductName = product.Name,
            Unit = product.Unit,
            UnitPrice = product.SellingPrice,
            Quantity = quantity,
            LineTotal = CalculateLineTotal(quantity, product.SellingPrice)
        };
    }

    /// <summary>
    /// The single rounding rule for line totals. Midpoints round away from zero, which matches
    /// the rounding the database uses to verify stored line totals.
    /// </summary>
    public static decimal CalculateLineTotal(decimal quantity, decimal unitPrice)
    {
        return Math.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero);
    }
}
