using ShopMate.Business.Entities;

namespace ShopMate.Business.Persistence;

public interface IProductRepository
{
    /// <summary>Tracked: changes are saved by <see cref="IUnitOfWork.SaveChangesAsync"/>.</summary>
    Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken);

    /// <summary>
    /// Read-only: the products with the given ids (missing ids are simply absent). Inside a transaction the rows stay
    /// share-locked until it ends, so a concurrent deactivation or price change waits for the sale that read them and
    /// a sale can never be saved with a product state that was changed in the meantime.
    /// </summary>
    Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken);

    /// <summary>Read-only list of active products, optionally filtered by name (substring match), ordered by name.</summary>
    Task<IReadOnlyList<Product>> ListActiveAsync(string? nameFilter, CancellationToken cancellationToken);

    /// <summary>True if another active product already uses this name (case-insensitive).</summary>
    Task<bool> ActiveNameExistsAsync(string name, int? excludeProductId, CancellationToken cancellationToken);

    void Add(Product product);
}
