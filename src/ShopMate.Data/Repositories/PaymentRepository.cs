using Microsoft.EntityFrameworkCore;

using ShopMate.Business.Entities;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;

namespace ShopMate.Data.Repositories;

internal sealed class PaymentRepository(ShopMateDbContext dbContext) : IPaymentRepository
{
    public void Add(Payment payment)
    {
        dbContext.Payments.Add(payment);
    }

    public Task<Payment?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken)
    {
        // Uses the unique filtered index UX_Payments_IdempotencyKey.
        return dbContext.Payments
            .AsNoTracking()
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.IdempotencyKey == idempotencyKey, cancellationToken);
    }

    public Task<Payment?> GetForReversalAsync(int paymentId, CancellationToken cancellationToken)
    {
        return dbContext.Payments
            .Include(p => p.Allocations)
            .ThenInclude(a => a.CreditSale)
            .FirstOrDefaultAsync(p => p.Id == paymentId, cancellationToken);
    }

    public async Task<IReadOnlyList<Payment>> ListForCustomerWithAllocationsAsync(int customerId, CancellationToken cancellationToken)
    {
        return await dbContext.Payments
            .AsNoTracking()
            .Include(p => p.Allocations)
            .Where(p => p.CustomerId == customerId)
            .OrderBy(p => p.PaymentDate)
            .ThenBy(p => p.Id)
            .ToListAsync(cancellationToken);
    }
}
