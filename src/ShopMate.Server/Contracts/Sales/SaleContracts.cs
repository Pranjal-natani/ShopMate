using System.ComponentModel.DataAnnotations;

using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Persistence;

namespace ShopMate.Server.Contracts.Sales;

/// <summary>
/// A credit sale request. Only product ids and quantities are accepted: prices, totals and the due date are
/// always determined by the backend.
/// </summary>
public sealed class CreateSaleRequest
{
    /// <example>201</example>
    [Required]
    public int? CustomerId { get; init; }

    /// <summary>1 to 100 different products.</summary>
    [Required]
    [MinLength(1)]
    [MaxLength(100)]
    public List<SaleItemRequest>? Items { get; init; }
}

public sealed class SaleItemRequest
{
    /// <example>301</example>
    [Required]
    public int? ProductId { get; init; }

    /// <summary>Greater than zero, at most 3 decimal places (for example 1.250 kg). Whole numbers for PIECE and PACKET.</summary>
    /// <example>2</example>
    [Required]
    public decimal? Quantity { get; init; }
}

public sealed record SaleItemResponse(
    int ProductId, string ProductName, MeasurementUnit Unit, decimal UnitPrice, decimal Quantity, decimal LineTotal)
{
    public static SaleItemResponse From(CreditSaleItem item)
    {
        return new SaleItemResponse(item.ProductId, item.ProductName, item.Unit, item.UnitPrice, item.Quantity, item.LineTotal);
    }

    public static SaleItemResponse From(SaleItemSnapshot item)
    {
        return new SaleItemResponse(item.ProductId, item.ProductName, item.Unit, item.UnitPrice, item.Quantity, item.LineTotal);
    }
}

/// <summary>
/// How much of one payment was applied to this sale. A reversed payment's allocation is kept as history
/// (<paramref name="IsReversed"/> = true) but no longer counts towards the sale's paid amount.
/// </summary>
public sealed record SaleAllocationResponse(int PaymentId, DateOnly PaymentDate, PaymentMethod Method, decimal Amount, bool IsReversed);

/// <summary>
/// Corrects a recorded sale (Shopkeeper only). The listed items replace the sale's items; products not listed are
/// removed. The sale date, due date and customer never change.
/// </summary>
public sealed class CorrectSaleRequest
{
    /// <summary>The sale's correctionCount as shown when the correction was prepared (protects against stale edits).</summary>
    /// <example>0</example>
    [Required]
    [Range(0, int.MaxValue)]
    public int? ExpectedCorrectionCount { get; init; }

    /// <summary>Why the sale is corrected (required, kept in the correction history).</summary>
    /// <example>Quantity entered as 20 instead of 2</example>
    [Required]
    [StringLength(CreditSaleCorrection.MaxReasonLength)]
    public string? Reason { get; init; }

    /// <summary>1 to 100 different products.</summary>
    [Required]
    [MinLength(1)]
    [MaxLength(100)]
    public List<CorrectSaleItemRequest>? Items { get; init; }
}

public sealed class CorrectSaleItemRequest
{
    /// <example>301</example>
    [Required]
    public int? ProductId { get; init; }

    /// <summary>Greater than zero, at most 3 decimal places. Whole numbers for PIECE and PACKET.</summary>
    /// <example>2</example>
    [Required]
    public decimal? Quantity { get; init; }

    /// <summary>
    /// Optional explicit price correction (greater than zero, at most 2 decimals). When omitted, an existing line keeps
    /// its original price and a newly added product uses its current catalogue price.
    /// </summary>
    public decimal? UnitPrice { get; init; }
}

/// <summary>Response of POST /api/sales/{saleId}/corrections.</summary>
public sealed record SaleCorrectionResultResponse(
    long CorrectionId,
    decimal PreviousTotal,
    decimal NewTotal,
    decimal CustomerOutstanding,
    decimal CustomerAvailableCredit,
    SaleDetailResponse Sale,
    string Message);

/// <summary>One entry of a sale's correction history, with complete item snapshots before and after.</summary>
public sealed record SaleCorrectionResponse(
    long CorrectionId,
    DateTime CorrectedAt,
    int CorrectedByUserId,
    string CorrectedByName,
    string Reason,
    decimal PreviousTotal,
    decimal NewTotal,
    decimal PaidAmount,
    IReadOnlyList<SaleItemResponse> PreviousItems,
    IReadOnlyList<SaleItemResponse> NewItems)
{
    public static SaleCorrectionResponse From(SaleCorrectionEntry entry)
    {
        return new SaleCorrectionResponse(
            entry.Id,
            DateTime.SpecifyKind(entry.CorrectedAt, DateTimeKind.Utc),
            entry.CorrectedByUserId,
            entry.CorrectedByName,
            entry.Reason,
            entry.PreviousTotal,
            entry.NewTotal,
            entry.PaidAmount,
            entry.PreviousItems.Select(SaleItemResponse.From).ToList(),
            entry.NewItems.Select(SaleItemResponse.From).ToList());
    }
}

/// <summary>Response of POST /api/sales.</summary>
public sealed record RecordedSaleResponse(
    int SaleId,
    int CustomerId,
    DateOnly SaleDate,
    DateOnly DueDate,
    decimal TotalAmount,
    SaleStatus Status,
    IReadOnlyList<SaleItemResponse> Items,
    decimal CustomerOutstanding,
    decimal CustomerAvailableCredit);

/// <summary>A sale with its items, balance, due state and the payments allocated to it.</summary>
public sealed record SaleDetailResponse(
    int SaleId,
    int CustomerId,
    DateOnly SaleDate,
    DateOnly DueDate,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal OutstandingAmount,
    SaleStatus Status,
    bool IsOverdue,
    IReadOnlyList<SaleItemResponse> Items,
    IReadOnlyList<SaleAllocationResponse> Allocations,
    int CorrectionCount)
{
    public static SaleDetailResponse From(CreditSale sale, DateOnly today)
    {
        return new SaleDetailResponse(
            sale.Id,
            sale.CustomerId,
            sale.SaleDate,
            sale.DueDate,
            sale.TotalAmount,
            sale.PaidAmount,
            sale.BalanceDue,
            sale.Status,
            sale.IsOverdueOn(today),
            sale.Items.OrderBy(i => i.Id).Select(SaleItemResponse.From).ToList(),
            sale.Allocations
                .OrderBy(a => a.PaymentId)
                .Select(a => new SaleAllocationResponse(a.PaymentId, a.Payment.PaymentDate, a.Payment.Method, a.Amount, a.Payment.IsReversed))
                .ToList(),
            sale.CorrectionCount);
    }
}

/// <summary>Sale list entry (no items).</summary>
public sealed record SaleSummaryResponse(
    int SaleId,
    int CustomerId,
    DateOnly SaleDate,
    DateOnly DueDate,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal OutstandingAmount,
    SaleStatus Status,
    bool IsOverdue,
    int CorrectionCount)
{
    public static SaleSummaryResponse From(CreditSale sale, DateOnly today)
    {
        return new SaleSummaryResponse(
            sale.Id, sale.CustomerId, sale.SaleDate, sale.DueDate, sale.TotalAmount, sale.PaidAmount,
            sale.BalanceDue, sale.Status, sale.IsOverdueOn(today), sale.CorrectionCount);
    }
}
