using ShopMate.Business.Enums;

namespace ShopMate.Business.Reports;

/// <summary>Which report to export. <see cref="All"/> exports the summary and all four reports.</summary>
public enum ReportKind
{
    All,
    Sales,
    Payments,
    Outstanding,
    Overdue
}

public enum ReportFormat
{
    Pdf,
    Xlsx
}

/// <summary>A credit sale with SaleDate in the period.</summary>
public sealed record SalesReportRow(
    int SaleId,
    DateOnly SaleDate,
    DateOnly DueDate,
    int CustomerId,
    string CustomerName,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal OutstandingAmount,
    SaleStatus Status);

/// <summary>
/// A payment with PaymentDate in the period. Reversed payments are listed (marked) for traceability but never counted
/// in any total.
/// </summary>
public sealed record PaymentReportRow(
    int PaymentId,
    DateOnly PaymentDate,
    int CustomerId,
    string CustomerName,
    PaymentMethod Method,
    decimal Amount,
    bool IsReversed = false);

/// <summary>A customer with a current outstanding balance (as of today).</summary>
public sealed record OutstandingReportRow(
    int CustomerId,
    string CustomerName,
    string Phone,
    CustomerStatus Status,
    decimal CreditLimit,
    decimal Outstanding,
    decimal AvailableCredit,
    decimal OverdueAmount);

/// <summary>An unpaid sale whose due date has passed (as of today).</summary>
public sealed record OverdueReportRow(
    int SaleId,
    int CustomerId,
    string CustomerName,
    string Phone,
    DateOnly SaleDate,
    DateOnly DueDate,
    int DaysOverdue,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal OutstandingAmount);

/// <summary>
/// Everything the report API and the PDF/Excel exports show. Totals are calculated here once, so the JSON API and
/// both export formats always agree.
/// </summary>
public sealed record ReportBundle(
    string? ShopName,
    ReportSummary Summary,
    IReadOnlyList<SalesReportRow> Sales,
    IReadOnlyList<PaymentReportRow> Payments,
    IReadOnlyList<OutstandingReportRow> Outstanding,
    IReadOnlyList<OverdueReportRow> Overdue,
    DateTime GeneratedAtUtc,
    string TimeZoneId)
{
    public decimal SalesTotal => Sales.Sum(s => s.TotalAmount);

    public decimal SalesPaidTotal => Sales.Sum(s => s.PaidAmount);

    public decimal SalesOutstandingTotal => Sales.Sum(s => s.OutstandingAmount);

    /// <summary>Valid (not reversed) payments only.</summary>
    public decimal PaymentsTotal => ValidPayments.Sum(p => p.Amount);

    public decimal CashTotal => ValidPayments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount);

    public decimal UpiTotal => ValidPayments.Where(p => p.Method == PaymentMethod.Upi).Sum(p => p.Amount);

    public int ValidPaymentsCount => ValidPayments.Count();

    public int ReversedPaymentsCount => Payments.Count(p => p.IsReversed);

    private IEnumerable<PaymentReportRow> ValidPayments => Payments.Where(p => !p.IsReversed);

    public decimal OutstandingTotal => Outstanding.Sum(o => o.Outstanding);

    public decimal OutstandingOverdueTotal => Outstanding.Sum(o => o.OverdueAmount);

    public decimal OverdueTotal => Overdue.Sum(o => o.OutstandingAmount);
}

public sealed record ReportFile(string FileName, string ContentType, byte[] Content);

/// <summary>Renders a report bundle into a file format.</summary>
public interface IReportRenderer
{
    ReportFormat Format { get; }

    string ContentType { get; }

    string FileExtension { get; }

    byte[] Render(ReportBundle bundle, ReportKind kind);
}
