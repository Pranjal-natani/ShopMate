using ShopMate.Business.Auth;
using ShopMate.Business.Customers;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Notifications;
using ShopMate.Business.Persistence;
using ShopMate.Business.Time;

namespace ShopMate.Business.Ledger;

/// <summary>Due state of one sale on a given day.</summary>
public enum DueStatus
{
    /// <summary>Fully paid.</summary>
    Paid,

    /// <summary>Unpaid and due later than the reminder window.</summary>
    Upcoming,

    /// <summary>Unpaid and due within the reminder window (including today).</summary>
    DueSoon,

    /// <summary>Unpaid and the due date has passed.</summary>
    Overdue
}

/// <summary>A customer's complete account: purchases with item snapshots, payments and FIFO allocations.</summary>
public sealed record CustomerLedger(
    Customer Customer,
    IReadOnlyList<CreditSale> Sales,
    IReadOnlyList<Payment> Payments,
    DateOnly Today,
    int DueSoonDays)
{
    public decimal OverdueAmount => Sales.Where(s => s.IsOverdueOn(Today)).Sum(s => s.BalanceDue);

    public decimal DueSoonAmount => Sales.Where(s => DueStatusOf(s) == DueStatus.DueSoon).Sum(s => s.BalanceDue);

    public DueStatus DueStatusOf(CreditSale sale)
    {
        if (sale.Status == SaleStatus.Paid)
        {
            return DueStatus.Paid;
        }

        if (sale.DueDate < Today)
        {
            return DueStatus.Overdue;
        }

        return sale.DueDate <= Today.AddDays(DueSoonDays) ? DueStatus.DueSoon : DueStatus.Upcoming;
    }
}

public sealed class LedgerService(
    ICustomerRepository customers,
    ICreditSaleRepository sales,
    IPaymentRepository payments,
    NotificationSettings notificationSettings,
    ShopClock clock)
{
    /// <summary>A Customer can only read their own ledger; other ids are reported as not found.</summary>
    public async Task<CustomerLedger> GetLedgerAsync(int customerId, Caller caller, CancellationToken cancellationToken)
    {
        await customers.EnsureCanAccessAsync(customerId, caller, cancellationToken);
        Customer customer = await customers.GetByIdAsync(customerId, cancellationToken)
            ?? throw new NotFoundException($"Customer {customerId} was not found.");

        IReadOnlyList<CreditSale> customerSales = await sales.ListForCustomerWithDetailsAsync(customerId, cancellationToken);
        IReadOnlyList<Payment> customerPayments = await payments.ListForCustomerWithAllocationsAsync(customerId, cancellationToken);
        return new CustomerLedger(customer, customerSales, customerPayments, clock.Today, notificationSettings.DueSoonDays);
    }
}
