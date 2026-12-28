using Microsoft.EntityFrameworkCore;

using ShopMate.Business.Entities;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;

namespace ShopMate.Data.Repositories;

internal sealed class ProductRepository(ShopMateDbContext dbContext) : IProductRepository
{
    public Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken)
    {
        return dbContext.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
    }

    public async Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken)
    {
        // HOLDLOCK keeps shared locks on the rows read until the transaction ends. Sales do not block each other
        // (shared locks are compatible), but an UPDATE of these products waits until the sale has committed.
        // The in-memory test provider has no SQL and no locks.
        IQueryable<Product> source = dbContext.Database.IsSqlServer()
            ? dbContext.Products.FromSqlRaw("SELECT * FROM [Products] WITH (HOLDLOCK, ROWLOCK)")
            : dbContext.Products;

        return await source.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Product>> ListActiveAsync(string? nameFilter, CancellationToken cancellationToken)
    {
        // Served by the filtered index UX_Products_Name_Active (active rows only, includes Unit and SellingPrice).
        IQueryable<Product> query = dbContext.Products.AsNoTracking().Where(p => p.IsActive);
        if (nameFilter is not null)
        {
            query = query.Where(p => p.Name.Contains(nameFilter));
        }

        return await query.OrderBy(p => p.Name).ToListAsync(cancellationToken);
    }

    public Task<bool> ActiveNameExistsAsync(string name, int? excludeProductId, CancellationToken cancellationToken)
    {
        return dbContext.Products.AnyAsync(
            p => p.IsActive && p.Name == name && (excludeProductId == null || p.Id != excludeProductId),
            cancellationToken);
    }

    public void Add(Product product)
    {
        dbContext.Products.Add(product);
    }
}
