using Microsoft.EntityFrameworkCore;

using ShopMate.Business.Entities;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;

namespace ShopMate.Data.Repositories;

internal sealed class CreditLimitHistoryRepository(ShopMateDbContext dbContext) : ICreditLimitHistoryRepository
{
    public void Add(CreditLimitHistory entry)
    {
        dbContext.CreditLimitHistory.Add(entry);
    }

    public async Task<PagedResult<CreditLimitChange>> ListForCustomerAsync(
        int customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        IQueryable<CreditLimitHistory> entries = dbContext.CreditLimitHistory.AsNoTracking().Where(h => h.CustomerId == customerId);
        int total = await entries.CountAsync(cancellationToken);

        // Uses IX_CreditLimitHistory_CustomerId_ChangedAt.
        List<CreditLimitChange> items = await (
                from h in entries
                join u in dbContext.Users on h.ChangedByUserId equals u.Id into users
                from u in users.DefaultIfEmpty()
                orderby h.ChangedAt descending, h.Id descending
                select new CreditLimitChange(
                    h.Id, h.PreviousCreditLimit, h.NewCreditLimit, h.ChangedByUserId, u == null ? string.Empty : u.FullName, h.ChangedAt))
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<CreditLimitChange>(items, page, pageSize, total);
    }
}
