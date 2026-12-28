using Microsoft.EntityFrameworkCore;

using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;

namespace ShopMate.Data.Repositories;

internal sealed class CreditSaleRepository(ShopMateDbContext dbContext) : ICreditSaleRepository
{
    public void Add(CreditSale sale)
    {
        dbContext.CreditSales.Add(sale);
    }

    public Task<CreditSale?> GetWithDetailsAsync(int saleId, CancellationToken cancellationToken)
    {
        return WithDetails().FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);
    }

    public Task<CreditSale?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken)
    {
        // Uses the unique filtered index UX_CreditSales_IdempotencyKey.
        return WithDetails().FirstOrDefaultAsync(s => s.IdempotencyKey == idempotencyKey, cancellationToken);
    }

    public async Task<IReadOnlyList<CreditSale>> ListAsync(
        int? customerId, DateOnly? from, DateOnly? to, int maxResults, CancellationToken cancellationToken)
    {
        IQueryable<CreditSale> query = dbContext.CreditSales.AsNoTracking();
        if (customerId is not null)
        {
            query = query.Where(s => s.CustomerId == customerId);
        }

        if (from is not null)
        {
            query = query.Where(s => s.SaleDate >= from);
        }

        if (to is not null)
        {
            query = query.Where(s => s.SaleDate <= to);
        }

        return await query
            .OrderByDescending(s => s.SaleDate)
            .ThenByDescending(s => s.Id)
            .Take(maxResults)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CreditSale>> GetOpenSalesInFifoOrderAsync(int customerId, CancellationToken cancellationToken)
    {
        // Uses IX_CreditSales_CustomerId_SaleDate (CustomerId, SaleDate, Id): deterministic FIFO order.
        return await dbContext.CreditSales
            .Where(s => s.CustomerId == customerId && s.Status != SaleStatus.Paid)
            .OrderBy(s => s.SaleDate)
            .ThenBy(s => s.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<CreditSale?> GetForCorrectionAsync(int saleId, CancellationToken cancellationToken)
    {
        return dbContext.CreditSales.Include(s => s.Items).FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);
    }

    public void RemoveItem(CreditSaleItem item)
    {
        dbContext.CreditSaleItems.Remove(item);
    }

    public async Task<IReadOnlyList<CreditSale>> ListForCustomerWithDetailsAsync(int customerId, CancellationToken cancellationToken)
    {
        return await WithDetails()
            .Where(s => s.CustomerId == customerId)
            .OrderBy(s => s.SaleDate)
            .ThenBy(s => s.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CreditSale>> GetOpenSalesWithoutNotificationAsync(
        DateOnly? dueFrom, DateOnly dueTo, NotificationType type, CancellationToken cancellationToken)
    {
        // Uses the filtered index IX_CreditSales_Open_DueDate (unpaid sales only).
        IQueryable<CreditSale> query = dbContext.CreditSales.AsNoTracking()
            .Where(s => s.Status != SaleStatus.Paid && s.DueDate <= dueTo);
        if (dueFrom is not null)
        {
            query = query.Where(s => s.DueDate >= dueFrom);
        }

        return await query
            .Where(s => !dbContext.Notifications.Any(n => n.CreditSaleId == s.Id && n.Type == type))
            .OrderBy(s => s.DueDate)
            .ThenBy(s => s.Id)
            .ToListAsync(cancellationToken);
    }

    private IQueryable<CreditSale> WithDetails()
    {
        return dbContext.CreditSales
            .AsNoTracking()
            .Include(s => s.Items)
            .Include(s => s.Allocations)
            .ThenInclude(a => a.Payment)
            .AsSplitQuery();
    }
}
