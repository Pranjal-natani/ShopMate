using Microsoft.EntityFrameworkCore;

using ShopMate.Business.Entities;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;

namespace ShopMate.Data.Repositories;

internal sealed class CreditSaleCorrectionRepository(ShopMateDbContext dbContext) : ICreditSaleCorrectionRepository
{
    public void Add(CreditSaleCorrection correction)
    {
        dbContext.CreditSaleCorrections.Add(correction);
    }

    public async Task<IReadOnlyList<SaleCorrectionEntry>> ListForSaleAsync(int saleId, CancellationToken cancellationToken)
    {
        // Uses IX_CreditSaleCorrections_CreditSaleId_CorrectedAt.
        var rows = await (
                from c in dbContext.CreditSaleCorrections.AsNoTracking()
                join u in dbContext.Users on c.CorrectedByUserId equals u.Id into users
                from u in users.DefaultIfEmpty()
                where c.CreditSaleId == saleId
                orderby c.CorrectedAt, c.Id
                select new { Correction = c, Name = u == null ? string.Empty : u.FullName })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new SaleCorrectionEntry(
                r.Correction.Id,
                r.Correction.CreditSaleId,
                r.Correction.Reason,
                r.Correction.PreviousTotal,
                r.Correction.NewTotal,
                r.Correction.PaidAmount,
                SaleItemSnapshot.Deserialize(r.Correction.PreviousItems),
                SaleItemSnapshot.Deserialize(r.Correction.NewItems),
                r.Correction.CorrectedByUserId,
                r.Name,
                r.Correction.CorrectedAt))
            .ToList();
    }
}
