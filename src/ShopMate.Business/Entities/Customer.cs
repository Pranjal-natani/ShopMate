using ShopMate.Business.Enums;

namespace ShopMate.Business.Entities;

public class Customer
{
    private decimal _outstandingBalance;

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public decimal CreditLimit { get; set; }

    /// <summary>
    /// Sum of the balances of this customer's sales. Set once when the customer is created; afterwards it changes only
    /// through <see cref="Charge"/>, <see cref="ApplyPayment"/>, <see cref="RevertPayment"/> and
    /// <see cref="ApplySaleCorrection"/>, in the same transaction as the sale, payment, reversal or correction.
    /// </summary>
    public decimal OutstandingBalance
    {
        get => _outstandingBalance;
        init => _outstandingBalance = value;
    }

    /// <summary>
    /// CreditLimit - OutstandingBalance. Not stored. May be negative when the Shopkeeper lowers the
    /// limit below the outstanding balance; new credit sales are then rejected.
    /// </summary>
    public decimal AvailableCredit => CreditLimit - OutstandingBalance;

    public CustomerStatus Status { get; set; } = CustomerStatus.Active;

    /// <summary>
    /// The customer's login account (Customer role), created together with the customer in one transaction. Required:
    /// the database rejects a customer without a login, and one login belongs to at most one customer.
    /// </summary>
    public int UserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public int CreatedByUserId { get; set; }

    public DateTime? UpdatedAt { get; set; }

    /// <summary>
    /// Optimistic concurrency token. Every sale, payment, reversal, sale correction and credit-limit change updates this
    /// row, so concurrent financial operations for the same customer cannot both succeed.
    /// </summary>
    public byte[] RowVersion { get; private set; } = [];

    public List<CreditSale> Sales { get; } = [];

    public List<Payment> Payments { get; } = [];

    /// <summary>A new credit sale adds its total to the outstanding balance.</summary>
    public void Charge(decimal amount, DateTime changedAtUtc)
    {
        if (amount <= 0)
        {
            throw new InvalidOperationException($"Cannot charge {amount} to customer {Id}: the amount must be positive.");
        }

        SetOutstanding(OutstandingBalance + amount, changedAtUtc);
    }

    /// <summary>A payment reduces the outstanding balance; it can never pay more than is outstanding.</summary>
    public void ApplyPayment(decimal amount, DateTime changedAtUtc)
    {
        if (amount <= 0 || amount > OutstandingBalance)
        {
            throw new InvalidOperationException(
                $"Cannot apply a payment of {amount} to customer {Id}: it must be positive and at most the outstanding balance ({OutstandingBalance}).");
        }

        SetOutstanding(OutstandingBalance - amount, changedAtUtc);
    }

    /// <summary>A reversed payment is owed again: its amount is added back to the outstanding balance.</summary>
    public void RevertPayment(decimal amount, DateTime changedAtUtc)
    {
        if (amount <= 0)
        {
            throw new InvalidOperationException($"Cannot take back a payment of {amount} from customer {Id}: the amount must be positive.");
        }

        SetOutstanding(OutstandingBalance + amount, changedAtUtc);
    }

    /// <summary>
    /// A corrected sale changes the outstanding balance by the difference between its new and previous total.
    /// The row is updated even when the difference is zero, so its RowVersion serializes the correction with any
    /// concurrent sale, payment or reversal of the same customer.
    /// </summary>
    public void ApplySaleCorrection(decimal difference, DateTime changedAtUtc)
    {
        SetOutstanding(OutstandingBalance + difference, changedAtUtc);
    }

    private void SetOutstanding(decimal newBalance, DateTime changedAtUtc)
    {
        if (newBalance < 0)
        {
            throw new InvalidOperationException(
                $"Customer {Id}: the outstanding balance cannot become negative ({OutstandingBalance} -> {newBalance}).");
        }

        _outstandingBalance = newBalance;
        UpdatedAt = changedAtUtc;
    }
}
