using ShopMate.Business.Persistence;

namespace ShopMate.Server.Contracts.Customers;

/// <param name="Id">History entry id.</param>
/// <param name="PreviousCreditLimit">Limit before the change; null for the first assignment at registration.</param>
/// <param name="NewCreditLimit">Limit after the change.</param>
/// <param name="ChangedByUserId">User who made the change.</param>
/// <param name="ChangedByName">Full name of that user.</param>
/// <param name="ChangedAt">Time of the change (UTC).</param>
public sealed record CreditLimitHistoryItemResponse(
    long Id, decimal? PreviousCreditLimit, decimal NewCreditLimit, int ChangedByUserId, string ChangedByName, DateTime ChangedAt);

/// <summary>GET /api/customers/{id}/credit-limit-history: newest entries first.</summary>
/// <param name="CustomerId">Customer id.</param>
/// <param name="Page">Page number (1-based).</param>
/// <param name="PageSize">Entries per page.</param>
/// <param name="TotalCount">Total number of entries.</param>
/// <param name="TotalPages">Total number of pages.</param>
/// <param name="Items">Entries of this page.</param>
public sealed record CreditLimitHistoryResponse(
    int CustomerId, int Page, int PageSize, int TotalCount, int TotalPages, IReadOnlyList<CreditLimitHistoryItemResponse> Items)
{
    public static CreditLimitHistoryResponse From(int customerId, PagedResult<CreditLimitChange> page)
    {
        return new CreditLimitHistoryResponse(
            customerId,
            page.Page,
            page.PageSize,
            page.TotalCount,
            page.TotalPages,
            page.Items
                .Select(c => new CreditLimitHistoryItemResponse(
                    c.Id, c.PreviousCreditLimit, c.NewCreditLimit, c.ChangedByUserId, c.ChangedByName,
                    DateTime.SpecifyKind(c.ChangedAt, DateTimeKind.Utc)))
                .ToList());
    }
}
