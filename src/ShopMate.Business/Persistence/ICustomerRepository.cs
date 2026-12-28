using ShopMate.Business.Entities;

namespace ShopMate.Business.Persistence;

public interface ICustomerRepository
{
    /// <summary>Tracked: changes are saved by <see cref="IUnitOfWork.SaveChangesAsync"/>.</summary>
    Task<Customer?> GetByIdAsync(int customerId, CancellationToken cancellationToken);

    /// <summary>The customer record linked to a Customer-role login, if any.</summary>
    Task<Customer?> GetByUserIdAsync(int userId, CancellationToken cancellationToken);

    /// <summary>Read-only search by name or phone (substring match), ordered by name then id; one page.</summary>
    Task<PagedResult<Customer>> SearchAsync(string? term, int page, int pageSize, CancellationToken cancellationToken);

    void Add(Customer customer);
}
