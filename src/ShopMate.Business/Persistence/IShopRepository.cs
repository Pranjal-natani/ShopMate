using ShopMate.Business.Entities;

namespace ShopMate.Business.Persistence;

public interface IShopRepository
{
    /// <summary>The single shop record, or null when the shop has not been initialized.</summary>
    Task<Shop?> GetAsync(CancellationToken cancellationToken);

    /// <summary>Tracked: changes are saved by <see cref="IUnitOfWork.SaveChangesAsync"/>.</summary>
    Task<Shop?> GetForUpdateAsync(CancellationToken cancellationToken);

    /// <summary>True once the shop has been initialized (the row is never deleted).</summary>
    Task<bool> ExistsAsync(CancellationToken cancellationToken);

    void Add(Shop shop);
}
