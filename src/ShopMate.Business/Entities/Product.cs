using ShopMate.Business.Enums;

namespace ShopMate.Business.Entities;

public class Product
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public MeasurementUnit Unit { get; set; }

    /// <summary>Current price per one <see cref="Unit"/>.</summary>
    public decimal SellingPrice { get; set; }

    /// <summary>Only active products can be selected for new sales. Products are deactivated, never deleted.</summary>
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }
}
