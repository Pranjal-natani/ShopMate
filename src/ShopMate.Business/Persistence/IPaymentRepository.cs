using ShopMate.Business.Entities;

namespace ShopMate.Business.Persistence;

public interface IPaymentRepository
{
    void Add(Payment payment);

    /// <summary>Read-only, with allocations: the payment created with this Idempotency-Key, if any.</summary>
    Task<Payment?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken);

    /// <summary>Tracked, with its allocations and the sales they were applied to: the payment to be reversed.</summary>
    Task<Payment?> GetForReversalAsync(int paymentId, CancellationToken cancellationToken);

    /// <summary>Read-only: all of the customer's payments (including reversed ones), oldest first, with their allocations.</summary>
    Task<IReadOnlyList<Payment>> ListForCustomerWithAllocationsAsync(int customerId, CancellationToken cancellationToken);
}
