using ShopMate.Business.Entities;
using ShopMate.Business.Enums;

namespace ShopMate.Business.Persistence;

public interface ICreditSaleRepository
{
    void Add(CreditSale sale);

    /// <summary>Read-only, with items and payment allocations (including their payments).</summary>
    Task<CreditSale?> GetWithDetailsAsync(int saleId, CancellationToken cancellationToken);

    /// <summary>Read-only, with items and allocations: the sale created with this Idempotency-Key, if any.</summary>
    Task<CreditSale?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken);

    /// <summary>Read-only sale list (no items), newest first, optionally filtered by customer and sale-date range.</summary>
    Task<IReadOnlyList<CreditSale>> ListAsync(
        int? customerId, DateOnly? from, DateOnly? to, int maxResults, CancellationToken cancellationToken);

    /// <summary>Tracked: the customer's unpaid and partially paid sales, oldest first (SaleDate, then Id) for FIFO allocation.</summary>
    Task<IReadOnlyList<CreditSale>> GetOpenSalesInFifoOrderAsync(int customerId, CancellationToken cancellationToken);

    /// <summary>Tracked, with its items: the sale to be corrected.</summary>
    Task<CreditSale?> GetForCorrectionAsync(int saleId, CancellationToken cancellationToken);

    /// <summary>Deletes an item line of a tracked sale (saved by the next SaveChanges, in the correction's transaction).</summary>
    void RemoveItem(CreditSaleItem item);

    /// <summary>Read-only: all of the customer's sales, oldest first, with items and allocations.</summary>
    Task<IReadOnlyList<CreditSale>> ListForCustomerWithDetailsAsync(int customerId, CancellationToken cancellationToken);

    /// <summary>
    /// Read-only: unpaid sales due between <paramref name="dueFrom"/> (inclusive, no lower bound when null) and
    /// <paramref name="dueTo"/> (inclusive) that do not have a notification of <paramref name="type"/> yet.
    /// </summary>
    Task<IReadOnlyList<CreditSale>> GetOpenSalesWithoutNotificationAsync(
        DateOnly? dueFrom, DateOnly dueTo, NotificationType type, CancellationToken cancellationToken);
}
