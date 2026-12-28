namespace ShopMate.Business.Entities;

/// <summary>
/// The part of a payment applied to one sale. CustomerId is part of both foreign keys, so the
/// database rejects an allocation linking a payment and a sale of different customers.
/// </summary>
public class PaymentAllocation
{
    public int Id { get; init; }

    public int PaymentId { get; init; }

    public int CreditSaleId { get; init; }

    public int CustomerId { get; init; }

    public decimal Amount { get; init; }

    public Payment Payment { get; init; } = null!;

    public CreditSale CreditSale { get; init; } = null!;
}
