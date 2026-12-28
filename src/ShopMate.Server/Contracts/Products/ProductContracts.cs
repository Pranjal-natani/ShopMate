using System.ComponentModel.DataAnnotations;

using ShopMate.Business.Entities;
using ShopMate.Business.Enums;

namespace ShopMate.Server.Contracts.Products;

public sealed class SaveProductRequest
{
    /// <summary>Unique among active products.</summary>
    /// <example>Rice 1kg</example>
    [Required]
    [StringLength(100)]
    public string Name { get; init; } = string.Empty;

    /// <summary>Price per one unit: greater than zero, at most 2 decimal places.</summary>
    /// <example>65.00</example>
    [Required]
    public decimal? SellingPrice { get; init; }

    /// <summary>KG, GRAM, LITRE, PIECE or PACKET. Defaults to PIECE when omitted.</summary>
    /// <example>PACKET</example>
    public MeasurementUnit? Unit { get; init; }
}

public sealed record ProductResponse(
    int ProductId,
    string Name,
    MeasurementUnit Unit,
    decimal SellingPrice,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? UpdatedAt)
{
    public static ProductResponse From(Product product)
    {
        return new ProductResponse(
            product.Id, product.Name, product.Unit, product.SellingPrice, product.IsActive, product.CreatedAt, product.UpdatedAt);
    }
}
