using ClosedXML.Excel;

using ShopMate.Business.Enums;
using ShopMate.Business.Reports;
using ShopMate.Data.Reports;

namespace ShopMate.Tests.Unit;

public class ReportRendererTests
{
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 20);

    private static ReportBundle Sample()
    {
        return new ReportBundle(
            "Sharma General Store",
            new ReportSummary(From, To, To, 1530.75m, 2, 600m, 2, 100m, 500m, 930.75m, 430.75m, 1, 1),
            [
                new SalesReportRow(11, new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 9), 1, "Amit Sharma", 1030.75m, 600m, 430.75m, SaleStatus.PartiallyPaid),
                new SalesReportRow(12, new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 22), 2, "Priya Singh", 500m, 0m, 500m, SaleStatus.Unpaid)
            ],
            [
                new PaymentReportRow(21, new DateOnly(2026, 12, 5), 1, "Amit Sharma", PaymentMethod.Cash, 100m),
                new PaymentReportRow(22, new DateOnly(2026, 12, 10), 1, "Amit Sharma", PaymentMethod.Upi, 500m)
            ],
            [
                new OutstandingReportRow(2, "Priya Singh", "9000000002", CustomerStatus.Active, 1000m, 500m, 500m, 0m),
                new OutstandingReportRow(1, "Amit Sharma", "9000000001", CustomerStatus.Blocked, 2000m, 430.75m, 1569.25m, 430.75m)
            ],
            [new OverdueReportRow(11, 1, "Amit Sharma", "9000000001", new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 9), 11, 1030.75m, 600m, 430.75m)],
            new DateTime(2026, 12, 20, 6, 30, 0, DateTimeKind.Utc),
            "Asia/Kolkata");
    }

    private static ReportBundle Empty()
    {
        return new ReportBundle(null, new ReportSummary(From, To, To, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), [], [], [], [], DateTime.UtcNow, "Asia/Kolkata");
    }

    [Fact]
    public void Pdf_contains_header_period_generation_time_summary_sections_and_totals()
    {
        (int pages, string text) = ReportFileReader.ReadPdf(new PdfReportRenderer().Render(Sample(), ReportKind.All));

        Assert.True(pages >= 1);
        foreach (string expected in new[]
                 {
                     "Sharma General Store", "Credit Sales, Payments, Outstanding and Overdue Report",
                     "Period: 2026-12-01 to 2026-12-20", "Balances as of: 2026-12-20", "Generated: 2026-12-20 12:00 (Asia/Kolkata)",
                     "Summary", "Credit Sales", "Payments Received", "Outstanding Balances", "Overdue Payments",
                     "Amit Sharma", "PARTIALLY_PAID", "UPI", "1,530.75", "930.75", "430.75", "1,569.25",
                     "Total (2 sales)", "Total (2 payments)", "Total (2 customers)", "Total (1 sales)", "Page 1 of"
                 })
        {
            Assert.Contains(expected, text, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(ReportKind.Sales, "Credit Sales Report", "Credit Sales", "Payments Received")]
    [InlineData(ReportKind.Payments, "Payments Received Report", "Payments Received", "Outstanding Balances")]
    [InlineData(ReportKind.Outstanding, "Outstanding Balance Report", "Outstanding Balances", "Overdue Payments")]
    [InlineData(ReportKind.Overdue, "Overdue Payments Report", "Overdue Payments", "Credit Sales")]
    public void Single_report_pdf_contains_only_that_report(ReportKind kind, string title, string section, string otherSection)
    {
        (_, string text) = ReportFileReader.ReadPdf(new PdfReportRenderer().Render(Sample(), kind));

        Assert.Contains(title, text, StringComparison.Ordinal);
        Assert.Contains(section, text, StringComparison.Ordinal);
        Assert.DoesNotContain(otherSection + " ", text.Replace(title, string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_pdf_is_valid_and_says_no_records()
    {
        (int pages, string text) = ReportFileReader.ReadPdf(new PdfReportRenderer().Render(Empty(), ReportKind.All));

        Assert.True(pages >= 1);
        Assert.Contains("ShopMate", text, StringComparison.Ordinal);
        Assert.Contains("No records.", text, StringComparison.Ordinal);
        Assert.Contains("0.00", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Excel_has_one_sheet_per_report_with_typed_cells_and_totals()
    {
        using XLWorkbook workbook = ReportFileReader.ReadExcel(new ExcelReportRenderer().Render(Sample(), ReportKind.All));

        Assert.Equal(["Summary", "Sales", "Payments", "Outstanding", "Overdue"], workbook.Worksheets.Select(w => w.Name));

        IXLWorksheet sales = workbook.Worksheet("Sales");
        Assert.Equal(["Sale #", "Sale date", "Due date", "Customer", "Total", "Paid", "Outstanding", "Status"],
            Enumerable.Range(1, 8).Select(c => sales.Cell(1, c).GetString()));
        Assert.Equal(XLDataType.Number, sales.Cell(2, 1).DataType);
        Assert.Equal(XLDataType.DateTime, sales.Cell(2, 2).DataType);
        Assert.Equal(new DateTime(2026, 12, 2), sales.Cell(2, 2).GetDateTime());
        Assert.Equal(1030.75m, ReportFileReader.Money(sales.Cell(2, 5)));
        Assert.Equal("#,##0.00", sales.Cell(2, 5).Style.NumberFormat.Format);
        Assert.Equal("PARTIALLY_PAID", sales.Cell(2, 8).GetString());
        int salesTotal = ReportFileReader.FindRow(sales, "Total");
        Assert.Equal((1530.75m, 600m, 930.75m),
            (ReportFileReader.Money(sales.Cell(salesTotal, 5)), ReportFileReader.Money(sales.Cell(salesTotal, 6)), ReportFileReader.Money(sales.Cell(salesTotal, 7))));

        IXLWorksheet payments = workbook.Worksheet("Payments");
        Assert.Equal(100m, ReportFileReader.Money(payments.Cell(ReportFileReader.FindRow(payments, "Cash"), 5)));
        Assert.Equal(500m, ReportFileReader.Money(payments.Cell(ReportFileReader.FindRow(payments, "UPI"), 5)));
        Assert.Equal(600m, ReportFileReader.Money(payments.Cell(ReportFileReader.FindRow(payments, "Total"), 5)));

        IXLWorksheet outstanding = workbook.Worksheet("Outstanding");
        int outstandingTotal = ReportFileReader.FindRow(outstanding, "Total");
        Assert.Equal((930.75m, 430.75m), (ReportFileReader.Money(outstanding.Cell(outstandingTotal, 6)), ReportFileReader.Money(outstanding.Cell(outstandingTotal, 8))));

        IXLWorksheet overdue = workbook.Worksheet("Overdue");
        Assert.Equal(11, overdue.Cell(2, 6).GetValue<int>());
        Assert.Equal(430.75m, ReportFileReader.Money(overdue.Cell(ReportFileReader.FindRow(overdue, "Total"), 9)));

        IXLWorksheet summary = workbook.Worksheet("Summary");
        Assert.Equal("Sharma General Store", summary.Cell(ReportFileReader.FindRow(summary, "Shop"), 2).GetString());
        Assert.Equal(new DateTime(2026, 12, 1), summary.Cell(ReportFileReader.FindRow(summary, "Period from"), 2).GetDateTime());
        Assert.Equal(1530.75m, ReportFileReader.Money(summary.Cell(ReportFileReader.FindRow(summary, "Total credit sales"), 2)));
        Assert.Equal(430.75m, ReportFileReader.Money(summary.Cell(ReportFileReader.FindRow(summary, "Overdue outstanding"), 2)));
        Assert.Contains("2026-12-20 12:00", summary.Cell(ReportFileReader.FindRow(summary, "Generated"), 2).GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReportKind.Sales, "Sales")]
    [InlineData(ReportKind.Payments, "Payments")]
    [InlineData(ReportKind.Outstanding, "Outstanding")]
    [InlineData(ReportKind.Overdue, "Overdue")]
    public void Single_report_workbook_has_summary_and_that_sheet(ReportKind kind, string sheet)
    {
        using XLWorkbook workbook = ReportFileReader.ReadExcel(new ExcelReportRenderer().Render(Sample(), kind));

        Assert.Equal(["Summary", sheet], workbook.Worksheets.Select(w => w.Name));
    }

    [Fact]
    public void Empty_workbook_has_headers_and_zero_totals()
    {
        using XLWorkbook workbook = ReportFileReader.ReadExcel(new ExcelReportRenderer().Render(Empty(), ReportKind.All));

        IXLWorksheet sales = workbook.Worksheet("Sales");
        Assert.Equal("Sale #", sales.Cell(1, 1).GetString());
        Assert.StartsWith("Total (0 sales)", sales.Cell(2, 1).GetString(), StringComparison.Ordinal);
        Assert.Equal(0m, ReportFileReader.Money(sales.Cell(2, 5)));
        Assert.Equal("ShopMate", workbook.Worksheet("Summary").Cell(1, 2).GetString());
    }
}
