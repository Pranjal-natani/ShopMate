using ShopMate.Business.Enums;

namespace ShopMate.Business.Entities;

public class CreditSale
{
    /// <summary>Fixed credit period: every sale is due 7 calendar days after the sale date.</summary>
    public const int CreditPeriodDays = 7;

    private readonly List<CreditSaleItem> _items = [];
    private decimal _totalAmount;

    // Used by EF Core when loading from the database.
    private CreditSale()
    {
    }

    /// <summary>
    /// Creates a sale. The due date is always calculated here and cannot be supplied or changed later.
    /// </summary>
    /// <param name="saleDate">Today's date in the shop's time zone.</param>
    public CreditSale(int customerId, DateOnly saleDate, int createdByUserId, DateTime createdAt)
    {
        CustomerId = customerId;
        SaleDate = saleDate;
        DueDate = saleDate.AddDays(CreditPeriodDays);
        CreatedByUserId = createdByUserId;
        CreatedAt = createdAt;
    }

    public int Id { get; private set; }

    public int CustomerId { get; private set; }

    public DateOnly SaleDate { get; private set; }

    /// <summary>SaleDate + 7 days, set by the constructor. Nobody can change it later, not even by a correction.</summary>
    public DateOnly DueDate { get; private set; }

    /// <summary>Sum of the item line totals; kept in step with <see cref="Items"/> by this class.</summary>
    public decimal TotalAmount
    {
        get => _totalAmount;
        init => _totalAmount = value;
    }

    /// <summary>Sum of the valid payment allocations against this sale.</summary>
    public decimal PaidAmount { get; private set; }

    /// <summary>TotalAmount - PaidAmount as stored by the database; lets queries filter and sort on it.</summary>
    public decimal OutstandingAmount { get; private set; }

    /// <summary>
    /// TotalAmount - PaidAmount calculated in memory. Use this in code: it is always current, while
    /// <see cref="OutstandingAmount"/> is only refreshed when the row is read from the database.
    /// </summary>
    public decimal BalanceDue => TotalAmount - PaidAmount;

    public SaleStatus Status { get; private set; } = SaleStatus.Unpaid;

    public DateTime CreatedAt { get; private set; }

    /// <summary>The Shopkeeper or Staff member who recorded the sale.</summary>
    public int CreatedByUserId { get; private set; }

    public Customer Customer { get; private set; } = null!;

    public IReadOnlyList<CreditSaleItem> Items => _items.AsReadOnly();

    public List<PaymentAllocation> Allocations { get; } = [];

    /// <summary>Client-supplied Idempotency-Key. Required and unique: repeating it returns this sale.</summary>
    public string IdempotencyKey { get; private set; } = string.Empty;

    /// <summary>SHA-256 fingerprint (64 hex characters) of the original request.</summary>
    public string IdempotencyRequestHash { get; private set; } = string.Empty;

    public void SetIdempotency(string key, string requestHash)
    {
        IdempotencyKey = key;
        IdempotencyRequestHash = requestHash;
    }

    /// <summary>Overdue: not fully paid and the due date has passed (paying on the due date is on time).</summary>
    public bool IsOverdueOn(DateOnly today)
    {
        return Status != SaleStatus.Paid && DueDate < today;
    }

    /// <summary>
    /// Number of corrections applied to this sale. Also an optimistic concurrency token: a correction prepared from an
    /// outdated view of the sale, or a payment allocated while a correction commits, fails instead of overwriting.
    /// </summary>
    public int CorrectionCount { get; private set; }

    /// <summary>Applies part of a payment and moves the status to PartiallyPaid or Paid.</summary>
    public void ApplyPayment(decimal amount)
    {
        if (amount <= 0 || amount > BalanceDue)
        {
            throw new InvalidOperationException(
                $"Cannot apply {amount} to sale {Id}: the amount must be positive and at most the balance due ({BalanceDue}).");
        }

        PaidAmount += amount;
        UpdateStatus();
    }

    /// <summary>
    /// Takes back an amount that a now reversed payment had paid on this sale and moves the status back to Unpaid or
    /// PartiallyPaid. The allocation row itself is kept as history.
    /// </summary>
    public void RevertPayment(decimal amount)
    {
        if (amount <= 0 || amount > PaidAmount)
        {
            throw new InvalidOperationException(
                $"Cannot take back {amount} from sale {Id}: the amount must be positive and at most the paid amount ({PaidAmount}).");
        }

        PaidAmount -= amount;
        UpdateStatus();
    }

    /// <summary>Adds an item line while the sale is being recorded (before it is saved) and adds it to the total.</summary>
    public void AddItem(CreditSaleItem item)
    {
        if (Id != 0)
        {
            throw new InvalidOperationException($"Sale {Id} is already recorded: change its items with {nameof(CorrectItems)}.");
        }

        if (_items.Any(i => i.ProductId == item.ProductId))
        {
            throw new InvalidOperationException($"Product {item.ProductId} is already a line of this sale.");
        }

        _items.Add(item);
        _totalAmount += item.LineTotal;
    }

    /// <summary>
    /// Replaces the item lines with <paramref name="correctedItems"/> and applies the corrected total (their sum).
    /// A product already on the sale keeps its line, whose recorded name and unit never change: only its quantity, unit
    /// price and line total are taken from the corrected item. Other products are added as new lines, and lines whose
    /// product is not in the correction are removed. Everything is validated before anything changes.
    /// </summary>
    /// <returns>The removed lines, which must also be deleted from storage.</returns>
    public IReadOnlyList<CreditSaleItem> CorrectItems(IReadOnlyList<CreditSaleItem> correctedItems)
    {
        decimal newTotal = correctedItems.Sum(i => i.LineTotal);
        EnsureValidCorrectedItems(correctedItems);
        EnsureValidCorrectedTotal(newTotal);
        // Nothing has changed yet: from here on the correction cannot fail halfway.

        Dictionary<int, CreditSaleItem> current = _items.ToDictionary(i => i.ProductId);
        HashSet<int> kept = correctedItems.Select(i => i.ProductId).ToHashSet();
        List<CreditSaleItem> removed = _items.Where(i => !kept.Contains(i.ProductId)).ToList();
        foreach (CreditSaleItem item in removed)
        {
            _items.Remove(item);
        }

        foreach (CreditSaleItem corrected in correctedItems)
        {
            if (current.TryGetValue(corrected.ProductId, out CreditSaleItem? item))
            {
                item.UnitPrice = corrected.UnitPrice;
                item.Quantity = corrected.Quantity;
                item.LineTotal = corrected.LineTotal;
            }
            else
            {
                _items.Add(corrected);
            }
        }

        SetCorrectedTotal(newTotal);
        return removed;
    }

    /// <summary>
    /// Sets the already validated corrected total and recalculates the status from the unchanged paid amount.
    /// The sale date, due date and customer never change.
    /// </summary>
    private void SetCorrectedTotal(decimal newTotal)
    {
        _totalAmount = newTotal;
        CorrectionCount++;
        UpdateStatus();
    }

    private static void EnsureValidCorrectedItems(IReadOnlyList<CreditSaleItem> correctedItems)
    {
        if (correctedItems.Count == 0 || correctedItems.Select(i => i.ProductId).Distinct().Count() != correctedItems.Count)
        {
            throw new InvalidOperationException("A corrected sale needs at least one line and at most one line per product.");
        }

        foreach (CreditSaleItem item in correctedItems)
        {
            if (item.Quantity <= 0 || item.UnitPrice <= 0 || item.LineTotal <= 0
                || item.LineTotal != CreditSaleItem.CalculateLineTotal(item.Quantity, item.UnitPrice))
            {
                throw new InvalidOperationException(
                    $"Invalid corrected line for product {item.ProductId}: quantity, unit price and line total must be positive and consistent.");
            }
        }
    }

    private void EnsureValidCorrectedTotal(decimal newTotal)
    {
        if (newTotal <= 0 || newTotal < PaidAmount)
        {
            throw new InvalidOperationException(
                $"Cannot correct sale {Id} to {newTotal}: the total must be positive and at least the paid amount ({PaidAmount}).");
        }
    }

    private void UpdateStatus()
    {
        Status = PaidAmount == 0 ? SaleStatus.Unpaid
            : PaidAmount == TotalAmount ? SaleStatus.Paid
            : SaleStatus.PartiallyPaid;
    }
}
