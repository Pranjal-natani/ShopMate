using Microsoft.EntityFrameworkCore;

using ShopMate.Business.Entities;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;

namespace ShopMate.Data.Repositories;

internal sealed class ShopRepository(ShopMateDbContext dbContext) : IShopRepository
{
    public Task<Shop?> GetAsync(CancellationToken cancellationToken)
    {
        // At most one row exists (CHECK SingletonKey = 1 and unique index UX_Shops_SingletonKey).
        return dbContext.Shops.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
    }

    public Task<Shop?> GetForUpdateAsync(CancellationToken cancellationToken)
    {
        return dbContext.Shops.FirstOrDefaultAsync(cancellationToken);
    }

    public Task<bool> ExistsAsync(CancellationToken cancellationToken)
    {
        return dbContext.Shops.AnyAsync(cancellationToken);
    }

    public void Add(Shop shop)
    {
        dbContext.Shops.Add(shop);
    }
}
