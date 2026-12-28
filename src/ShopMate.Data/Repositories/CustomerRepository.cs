using Microsoft.EntityFrameworkCore;

using ShopMate.Business.Entities;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;

namespace ShopMate.Data.Repositories;

internal sealed class CustomerRepository(ShopMateDbContext dbContext) : ICustomerRepository
{
    public Task<Customer?> GetByIdAsync(int customerId, CancellationToken cancellationToken)
    {
        return dbContext.Customers.FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken);
    }

    public Task<Customer?> GetByUserIdAsync(int userId, CancellationToken cancellationToken)
    {
        return dbContext.Customers.FirstOrDefaultAsync(c => c.UserId == userId, cancellationToken);
    }

    public async Task<PagedResult<Customer>> SearchAsync(string? term, int page, int pageSize, CancellationToken cancellationToken)
    {
        IQueryable<Customer> query = dbContext.Customers.AsNoTracking();

        if (term is not null)
        {
            // Phones are stored without spaces or dashes, so search with the same form.
            string phoneTerm = term.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
            query = query.Where(c => c.Name.Contains(term) || (phoneTerm.Length > 0 && c.Phone.Contains(phoneTerm)));
        }

        int total = await query.CountAsync(cancellationToken);
        List<Customer> items = await query
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<Customer>(items, page, pageSize, total);
    }

    public void Add(Customer customer)
    {
        dbContext.Customers.Add(customer);
    }
}
