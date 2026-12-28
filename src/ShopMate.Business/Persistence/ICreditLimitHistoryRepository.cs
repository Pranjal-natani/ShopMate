using ShopMate.Business.Entities;

namespace ShopMate.Business.Persistence;

/// <summary>One entry of a customer's credit-limit history, with the name of the user who made the change.</summary>
public sealed record CreditLimitChange(
    long Id,
    decimal? PreviousCreditLimit,
    decimal NewCreditLimit,
    int ChangedByUserId,
    string ChangedByName,
    DateTime ChangedAt);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public interface ICreditLimitHistoryRepository
{
    /// <summary>Saved together with the customer's new limit by the next SaveChanges (one transaction).</summary>
    void Add(CreditLimitHistory entry);

    /// <summary>Read-only, newest first (ChangedAt, then Id).</summary>
    Task<PagedResult<CreditLimitChange>> ListForCustomerAsync(
        int customerId, int page, int pageSize, CancellationToken cancellationToken);
}
