using System.Text.Json;
using System.Text.Json.Serialization;

using ShopMate.Business.Enums;

namespace ShopMate.Business.Entities;

/// <summary>
/// One correction of a credit sale: why, by whom, when, and complete item snapshots before and after.
/// Rows are never updated or deleted, so the original sale remains reconstructable even after the products change.
/// </summary>
public class CreditSaleCorrection
{
    public const int MaxReasonLength = 500;

    public long Id { get; set; }

    public int CreditSaleId { get; set; }

    /// <summary>Same customer as the sale (composite foreign key with the sale).</summary>
    public int CustomerId { get; set; }

    public string Reason { get; set; } = string.Empty;

    public decimal PreviousTotal { get; set; }

    public decimal NewTotal { get; set; }

    /// <summary>The sale's paid amount when it was corrected (unchanged by the correction).</summary>
    public decimal PaidAmount { get; set; }

    /// <summary>JSON array of <see cref="SaleItemSnapshot"/> before the correction.</summary>
    public string PreviousItems { get; set; } = "[]";

    /// <summary>JSON array of <see cref="SaleItemSnapshot"/> after the correction.</summary>
    public string NewItems { get; set; } = "[]";

    public int CorrectedByUserId { get; set; }

    public DateTime CorrectedAt { get; set; }

    public CreditSale CreditSale { get; set; } = null!;
}

/// <summary>An item line exactly as stored on the sale at one point in time.</summary>
public sealed record SaleItemSnapshot(
    int ProductId, string ProductName, MeasurementUnit Unit, decimal UnitPrice, decimal Quantity, decimal LineTotal)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static SaleItemSnapshot From(CreditSaleItem item)
    {
        return new SaleItemSnapshot(item.ProductId, item.ProductName, item.Unit, item.UnitPrice, item.Quantity, item.LineTotal);
    }

    public static string Serialize(IEnumerable<SaleItemSnapshot> items)
    {
        return JsonSerializer.Serialize(items.ToList(), Json);
    }

    public static IReadOnlyList<SaleItemSnapshot> Deserialize(string json)
    {
        return JsonSerializer.Deserialize<List<SaleItemSnapshot>>(json, Json) ?? [];
    }
}
