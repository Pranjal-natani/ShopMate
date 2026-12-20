namespace ShopMate.Business.Entities;

/// <summary>
/// The single shop this installation manages. The database allows at most one row.
/// </summary>
public class Shop
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Address { get; set; }

    public string? Phone { get; set; }

    /// <summary>
    /// Always 1. A CHECK constraint and a unique index on this column guarantee a single shop row.
    /// </summary>
    public byte SingletonKey { get; private set; } = 1;

    public DateTime CreatedAt { get; set; }

    /// <summary>The Admin who initialized the shop.</summary>
    public int CreatedByUserId { get; set; }
}
