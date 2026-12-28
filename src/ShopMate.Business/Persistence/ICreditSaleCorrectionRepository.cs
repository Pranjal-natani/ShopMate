using ShopMate.Business.Entities;

namespace ShopMate.Business.Persistence;

/// <summary>One correction of a sale with the name of the user who made it and the parsed item snapshots.</summary>
public sealed record SaleCorrectionEntry(
    long Id,
    int CreditSaleId,
    string Reason,
    decimal PreviousTotal,
    decimal NewTotal,
    decimal PaidAmount,
    IReadOnlyList<SaleItemSnapshot> PreviousItems,
    IReadOnlyList<SaleItemSnapshot> NewItems,
    int CorrectedByUserId,
    string CorrectedByName,
    DateTime CorrectedAt);

public interface ICreditSaleCorrectionRepository
{
    /// <summary>Saved with the corrected sale by the next SaveChanges (one transaction).</summary>
    void Add(CreditSaleCorrection correction);

    /// <summary>Read-only, oldest first (CorrectedAt, then Id).</summary>
    Task<IReadOnlyList<SaleCorrectionEntry>> ListForSaleAsync(int saleId, CancellationToken cancellationToken);
}
