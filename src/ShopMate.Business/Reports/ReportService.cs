using System.Globalization;

using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Business.Time;

namespace ShopMate.Business.Reports;

/// <param name="From">First day of the period (inclusive).</param>
/// <param name="To">Last day of the period (inclusive).</param>
/// <param name="AsOf">Shop date used for current balances and overdue status.</param>
/// <param name="TotalSales">Sum of credit sales with SaleDate in the period.</param>
/// <param name="PaymentsReceived">Sum of payments with PaymentDate in the period.</param>
/// <param name="TotalOutstanding">Current outstanding balance of all customers.</param>
/// <param name="OverdueOutstanding">Current unpaid amount of sales whose due date has passed.</param>
public sealed record ReportSummary(
    DateOnly From,
    DateOnly To,
    DateOnly AsOf,
    decimal TotalSales,
    int SalesCount,
    decimal PaymentsReceived,
    int PaymentsCount,
    decimal CashReceived,
    decimal UpiReceived,
    decimal TotalOutstanding,
    decimal OverdueOutstanding,
    int OverdueSalesCount,
    int CustomersWithOverdue);

/// <summary>
/// Shopkeeper reports and their PDF/Excel export.
/// The period filters sales (SaleDate) and payments (PaymentDate); outstanding and overdue figures are current
/// values as of today.
/// </summary>
public sealed class ReportService(
    IReportQueries reports,
    IShopRepository shops,
    IEnumerable<IReportRenderer> renderers,
    ShopClock clock)
{
    /// <summary>Defaults: <paramref name="to"/> = today, <paramref name="from"/> = first day of that month.</summary>
    public async Task<ReportSummary> GetSummaryAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        (DateOnly start, DateOnly end, DateOnly today) = ResolvePeriod(from, to);
        return await reports.GetSummaryAsync(start, end, today, cancellationToken);
    }

    /// <summary>Summary plus the four detailed reports, exactly as exported.</summary>
    public async Task<ReportBundle> GetDetailedAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        (DateOnly start, DateOnly end, DateOnly today) = ResolvePeriod(from, to);

        IReadOnlyList<SalesReportRow> sales = await reports.GetSalesAsync(start, end, cancellationToken);
        IReadOnlyList<PaymentReportRow> payments = await reports.GetPaymentsAsync(start, end, cancellationToken);
        IReadOnlyList<OutstandingReportRow> outstanding = await reports.GetOutstandingAsync(today, cancellationToken);
        IReadOnlyList<OverdueReportRow> overdue = await reports.GetOverdueAsync(today, cancellationToken);
        Shop? shop = await shops.GetAsync(cancellationToken);

        // The summary is derived from exactly these rows (not from separate aggregate queries), so the summary and
        // the report totals in a file can never disagree, even if a sale or payment is saved while the report runs.
        // Outstanding rows cover every customer with a balance; balances are never negative.
        ReportSummary summary = new(
            start, end, today,
            sales.Sum(s => s.TotalAmount), sales.Count,
            payments.Sum(p => p.Amount), payments.Count,
            payments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount),
            payments.Where(p => p.Method == PaymentMethod.Upi).Sum(p => p.Amount),
            outstanding.Sum(o => o.Outstanding),
            overdue.Sum(o => o.OutstandingAmount), overdue.Count, overdue.Select(o => o.CustomerId).Distinct().Count());

        return new ReportBundle(shop?.Name, summary, sales, payments, outstanding, overdue, clock.UtcNow, clock.TimeZone.Id);
    }

    public async Task<ReportFile> ExportAsync(
        ReportKind kind, ReportFormat format, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new BusinessException("report must be one of: all, sales, payments, outstanding, overdue.");
        }

        IReportRenderer renderer = renderers.FirstOrDefault(r => r.Format == format)
            ?? throw new BusinessException("format must be one of: pdf, xlsx.");

        ReportBundle bundle = await GetDetailedAsync(from, to, cancellationToken);
        byte[] content = renderer.Render(bundle, kind);
        string fileName = string.Create(CultureInfo.InvariantCulture,
            $"ShopMate_{kind}_{bundle.Summary.From:yyyy-MM-dd}_{bundle.Summary.To:yyyy-MM-dd}.{renderer.FileExtension}");
        return new ReportFile(fileName, renderer.ContentType, content);
    }

    private (DateOnly Start, DateOnly End, DateOnly Today) ResolvePeriod(DateOnly? from, DateOnly? to)
    {
        DateOnly today = clock.Today;
        DateOnly end = to ?? today;
        DateOnly start = from ?? new DateOnly(end.Year, end.Month, 1);
        if (start > end)
        {
            throw new BusinessException("'from' must not be after 'to'.");
        }

        return (start, end, today);
    }
}
