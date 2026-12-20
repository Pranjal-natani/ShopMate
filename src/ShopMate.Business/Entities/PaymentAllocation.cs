namespace ShopMate.Business.Entities;

/// <summary>
/// The part of a payment applied to one sale. CustomerId is part of both foreign keys, so the
/// database rejects an allocation linking a payment and a sale of different customers.
/// </summary>
public class PaymentAllocation
{
    public int Id { get; set; }

    public int PaymentId { get; set; }

    public int CreditSaleId { get; set; }

    public int CustomerId { get; set; }

    public decimal Amount { get; set; }

    public Payment Payment { get; set; } = null!;

    public CreditSale CreditSale { get; set; } = null!;
}
