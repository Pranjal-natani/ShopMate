namespace ShopMate.Business.Entities;

/// <summary>
/// One credit-limit assignment or change. Entries are only ever added, never
/// updated or deleted, so earlier limits remain preserved.
/// </summary>
public class CreditLimitHistory
{
    public long Id { get; set; }

    public int CustomerId { get; set; }

    /// <summary>Null for the first assignment (customer registration).</summary>
    public decimal? PreviousCreditLimit { get; set; }

    public decimal NewCreditLimit { get; set; }

    /// <summary>The Shopkeeper who assigned or changed the limit.</summary>
    public int ChangedByUserId { get; set; }

    /// <summary>UTC.</summary>
    public DateTime ChangedAt { get; set; }

    public Customer Customer { get; set; } = null!;
}
