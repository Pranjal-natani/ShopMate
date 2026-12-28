using System.Globalization;
using System.Text.Json;

using ShopMate.Business.Reports;

namespace ShopMate.Data.Reports;

internal enum ColumnKind
{
    Text,
    Integer,
    Date,
    Money
}

internal sealed record ReportColumn(string Header, float Width, ColumnKind Kind);

/// <summary>One report table. Rows and totals hold typed values (int, DateOnly, decimal, string) or null.</summary>
internal sealed record ReportSection(
    string Title,
    string SheetName,
    string Description,
    IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<object?[]> Rows,
    IReadOnlyList<object?[]> Totals);

internal sealed record SummaryLine(string Label, object Value, ColumnKind Kind);

/// <summary>
/// The single definition of what each exported report contains (columns, rows, totals), shared by the PDF and the
/// Excel renderer so both formats show the same data. Totals come from <see cref="ReportBundle"/>.
/// </summary>
internal static class ReportLayout
{
    public const string MoneyFormat = "#,##0.00";

    public static string Title(ReportKind kind)
    {
        return kind switch
        {
            ReportKind.Sales => "Credit Sales Report",
            ReportKind.Payments => "Payments Received Report",
            ReportKind.Outstanding => "Outstanding Balance Report",
            ReportKind.Overdue => "Overdue Payments Report",
            _ => "Credit Sales, Payments, Outstanding and Overdue Report"
        };
    }

    public static DateTime GeneratedAtShopTime(ReportBundle bundle)
    {
        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById(bundle.TimeZoneId);
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(bundle.GeneratedAtUtc, DateTimeKind.Utc), zone);
    }

    public static IReadOnlyList<SummaryLine> Header(ReportBundle bundle, ReportKind kind)
    {
        return
        [
            new("Shop", bundle.ShopName ?? "ShopMate", ColumnKind.Text),
            new("Report", Title(kind), ColumnKind.Text),
            new("Period from", bundle.Summary.From, ColumnKind.Date),
            new("Period to", bundle.Summary.To, ColumnKind.Date),
            new("Balances as of", bundle.Summary.AsOf, ColumnKind.Date),
            new("Generated", GeneratedAtShopTime(bundle).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " (" + bundle.TimeZoneId + ")", ColumnKind.Text)
        ];
    }

    public static IReadOnlyList<SummaryLine> Summary(ReportBundle bundle)
    {
        ReportSummary s = bundle.Summary;
        return
        [
            new("Total credit sales", s.TotalSales, ColumnKind.Money),
            new("Number of credit sales", s.SalesCount, ColumnKind.Integer),
            new("Payments received", s.PaymentsReceived, ColumnKind.Money),
            new("Number of payments", s.PaymentsCount, ColumnKind.Integer),
            new("Received in cash", s.CashReceived, ColumnKind.Money),
            new("Received by UPI", s.UpiReceived, ColumnKind.Money),
            new("Total outstanding (current)", s.TotalOutstanding, ColumnKind.Money),
            new("Overdue outstanding (current)", s.OverdueOutstanding, ColumnKind.Money),
            new("Overdue sales", s.OverdueSalesCount, ColumnKind.Integer),
            new("Customers with overdue amounts", s.CustomersWithOverdue, ColumnKind.Integer)
        ];
    }

    public static IReadOnlyList<ReportSection> Sections(ReportBundle bundle, ReportKind kind)
    {
        List<ReportSection> sections = [];
        string period = $"{Date(bundle.Summary.From)} to {Date(bundle.Summary.To)}";
        string asOf = Date(bundle.Summary.AsOf);

        if (kind is ReportKind.All or ReportKind.Sales)
        {
            sections.Add(new ReportSection(
                "Credit Sales", "Sales", $"Credit sales with a sale date from {period}.",
                [
                    new("Sale #", 0.7f, ColumnKind.Integer), new("Sale date", 1f, ColumnKind.Date), new("Due date", 1f, ColumnKind.Date),
                    new("Customer", 2.2f, ColumnKind.Text), new("Total", 1.1f, ColumnKind.Money), new("Paid", 1.1f, ColumnKind.Money),
                    new("Outstanding", 1.1f, ColumnKind.Money), new("Status", 1.3f, ColumnKind.Text)
                ],
                bundle.Sales.Select(r => new object?[]
                {
                    r.SaleId, r.SaleDate, r.DueDate, r.CustomerName, r.TotalAmount, r.PaidAmount, r.OutstandingAmount, Upper(r.Status)
                }).ToList(),
                [[$"Total ({bundle.Sales.Count} sales)", null, null, null, bundle.SalesTotal, bundle.SalesPaidTotal, bundle.SalesOutstandingTotal, null]]));
        }

        if (kind is ReportKind.All or ReportKind.Payments)
        {
            sections.Add(new ReportSection(
                "Payments Received", "Payments", $"Payments with a payment date from {period}.",
                [
                    new("Payment #", 0.8f, ColumnKind.Integer), new("Payment date", 1f, ColumnKind.Date),
                    new("Customer", 2.4f, ColumnKind.Text), new("Method", 0.8f, ColumnKind.Text), new("Amount", 1.1f, ColumnKind.Money)
                ],
                bundle.Payments.Select(r => new object?[]
                {
                    r.PaymentId, r.PaymentDate, r.CustomerName, r.IsReversed ? Upper(r.Method) + " (REVERSED)" : Upper(r.Method), r.Amount
                }).ToList(),
                PaymentFooter(bundle)));
        }

        if (kind is ReportKind.All or ReportKind.Outstanding)
        {
            sections.Add(new ReportSection(
                "Outstanding Balances", "Outstanding", $"Customers with an outstanding balance as of {asOf}.",
                [
                    new("Customer #", 0.8f, ColumnKind.Integer), new("Customer", 2f, ColumnKind.Text), new("Phone", 1.2f, ColumnKind.Text),
                    new("Status", 0.9f, ColumnKind.Text), new("Credit limit", 1.1f, ColumnKind.Money), new("Outstanding", 1.1f, ColumnKind.Money),
                    new("Available credit", 1.1f, ColumnKind.Money), new("Overdue", 1.1f, ColumnKind.Money)
                ],
                bundle.Outstanding.Select(r => new object?[]
                {
                    r.CustomerId, r.CustomerName, r.Phone, Upper(r.Status), r.CreditLimit, r.Outstanding, r.AvailableCredit, r.OverdueAmount
                }).ToList(),
                [[$"Total ({bundle.Outstanding.Count} customers)", null, null, null, null, bundle.OutstandingTotal, null, bundle.OutstandingOverdueTotal]]));
        }

        if (kind is ReportKind.All or ReportKind.Overdue)
        {
            sections.Add(new ReportSection(
                "Overdue Payments", "Overdue", $"Unpaid credit sales past their due date as of {asOf}.",
                [
                    new("Sale #", 0.7f, ColumnKind.Integer), new("Customer", 2f, ColumnKind.Text), new("Phone", 1.2f, ColumnKind.Text),
                    new("Sale date", 1f, ColumnKind.Date), new("Due date", 1f, ColumnKind.Date), new("Days overdue", 0.9f, ColumnKind.Integer),
                    new("Total", 1.1f, ColumnKind.Money), new("Paid", 1.1f, ColumnKind.Money), new("Outstanding", 1.1f, ColumnKind.Money)
                ],
                bundle.Overdue.Select(r => new object?[]
                {
                    r.SaleId, r.CustomerName, r.Phone, r.SaleDate, r.DueDate, r.DaysOverdue, r.TotalAmount, r.PaidAmount, r.OutstandingAmount
                }).ToList(),
                [[$"Total ({bundle.Overdue.Count} sales)", null, null, null, null, null,
                    bundle.Overdue.Sum(o => o.TotalAmount), bundle.Overdue.Sum(o => o.PaidAmount), bundle.OverdueTotal]]));
        }

        return sections;
    }

    /// <summary>Text form used by the PDF: money with two decimals and thousands separators, ISO dates.</summary>
    public static string Format(object? value, ColumnKind kind)
    {
        return value switch
        {
            null => string.Empty,
            decimal money => money.ToString(MoneyFormat, CultureInfo.InvariantCulture),
            DateOnly date => Date(date),
            int number => number.ToString(CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
        };
    }

    public static string Date(DateOnly date)
    {
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    /// <summary>Totals of valid payments; reversed payments are listed above but never counted.</summary>
    private static IReadOnlyList<object?[]> PaymentFooter(ReportBundle bundle)
    {
        List<object?[]> footer =
        [
            ["Cash", null, null, null, bundle.CashTotal],
            ["UPI", null, null, null, bundle.UpiTotal],
            [$"Total ({bundle.ValidPaymentsCount} payments)", null, null, null, bundle.PaymentsTotal]
        ];
        if (bundle.ReversedPaymentsCount > 0)
        {
            footer.Add([$"Reversed ({bundle.ReversedPaymentsCount} payments, not counted)", null, null, null, null]);
        }

        return footer;
    }

    /// <summary>Same names as the API (for example PARTIALLY_PAID, UPI).</summary>
    private static string Upper<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        return JsonNamingPolicy.SnakeCaseUpper.ConvertName(value.ToString());
    }
}
