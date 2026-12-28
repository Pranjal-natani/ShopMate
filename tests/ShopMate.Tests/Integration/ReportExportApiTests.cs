using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using ClosedXML.Excel;

using ShopMate.Business.Auth;

namespace ShopMate.Tests.Integration;

/// <summary>Own host (empty database) so totals are exact. The data is created once by the first test that needs it.</summary>
public class ReportExportApiTests : IClassFixture<ShopMateApiFactory>
{
    private const string Range = "from=2026-12-01&to=2026-12-11";
    private static readonly SemaphoreSlim SeedLock = new(1, 1);
    private static readonly HashSet<ShopMateApiFactory> Seeded = [];
    private readonly ShopMateApiFactory _factory;

    public ReportExportApiTests(ShopMateApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Pdf_export_contains_the_same_totals_as_the_report_api()
    {
        using HttpClient shopkeeper = await SeededShopkeeperAsync();
        JsonElement details = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/reports/details?{Range}"));

        HttpResponseMessage response = await shopkeeper.GetAsync($"/api/reports/export?format=pdf&{Range}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("ShopMate_All_2026-12-01_2026-12-11.pdf", response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        (_, string text) = ReportFileReader.ReadPdf(await response.Content.ReadAsByteArrayAsync());
        Assert.Contains("Test Shop", text, StringComparison.Ordinal);
        Assert.Contains("Period: 2026-12-01 to 2026-12-11", text, StringComparison.Ordinal);
        foreach (string total in new[] { "salesTotal", "paymentsTotal", "outstandingTotal", "overdueTotal" })
        {
            Assert.Contains(details.GetProperty(total).GetDecimal().ToString("#,##0.00", System.Globalization.CultureInfo.InvariantCulture), text, StringComparison.Ordinal);
        }

        Assert.Contains("180.13", text, StringComparison.Ordinal);
        Assert.Contains("PARTIALLY_PAID", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Excel_export_matches_the_report_api_with_numeric_cells()
    {
        using HttpClient shopkeeper = await SeededShopkeeperAsync();
        JsonElement summary = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/reports/summary?{Range}"));
        JsonElement details = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/reports/details?{Range}"));

        HttpResponseMessage response = await shopkeeper.GetAsync($"/api/reports/export?format=xlsx&{Range}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType?.MediaType);
        using XLWorkbook workbook = ReportFileReader.ReadExcel(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(["Summary", "Sales", "Payments", "Outstanding", "Overdue"], workbook.Worksheets.Select(w => w.Name));

        IXLWorksheet summarySheet = workbook.Worksheet("Summary");
        Assert.Equal(summary.GetProperty("totalSales").GetDecimal(), ReportFileReader.Money(summarySheet.Cell(ReportFileReader.FindRow(summarySheet, "Total credit sales"), 2)));
        Assert.Equal(summary.GetProperty("paymentsReceived").GetDecimal(), ReportFileReader.Money(summarySheet.Cell(ReportFileReader.FindRow(summarySheet, "Payments received"), 2)));
        Assert.Equal(summary.GetProperty("totalOutstanding").GetDecimal(), ReportFileReader.Money(summarySheet.Cell(ReportFileReader.FindRow(summarySheet, "Total outstanding"), 2)));
        Assert.Equal(summary.GetProperty("overdueOutstanding").GetDecimal(), ReportFileReader.Money(summarySheet.Cell(ReportFileReader.FindRow(summarySheet, "Overdue outstanding"), 2)));

        IXLWorksheet sales = workbook.Worksheet("Sales");
        Assert.Equal(details.GetProperty("sales").GetArrayLength(), ReportFileReader.FindRow(sales, "Total") - 2);
        Assert.Equal(details.GetProperty("salesTotal").GetDecimal(), ReportFileReader.Money(sales.Cell(ReportFileReader.FindRow(sales, "Total"), 5)));
        Assert.Equal(summary.GetProperty("totalSales").GetDecimal(), details.GetProperty("salesTotal").GetDecimal());

        IXLWorksheet payments = workbook.Worksheet("Payments");
        Assert.Equal(summary.GetProperty("cashReceived").GetDecimal(), ReportFileReader.Money(payments.Cell(ReportFileReader.FindRow(payments, "Cash"), 5)));
        Assert.Equal(summary.GetProperty("upiReceived").GetDecimal(), ReportFileReader.Money(payments.Cell(ReportFileReader.FindRow(payments, "UPI"), 5)));

        IXLWorksheet overdue = workbook.Worksheet("Overdue");
        Assert.Equal(summary.GetProperty("overdueOutstanding").GetDecimal(), ReportFileReader.Money(overdue.Cell(ReportFileReader.FindRow(overdue, "Total"), 9)));
        Assert.Equal(XLDataType.DateTime, overdue.Cell(2, 5).DataType);
    }

    [Fact]
    public async Task Date_range_filters_sales_and_payments_in_the_export()
    {
        using HttpClient shopkeeper = await SeededShopkeeperAsync();

        using XLWorkbook lastDay = ReportFileReader.ReadExcel(
            await (await shopkeeper.GetAsync("/api/reports/export?format=xlsx&report=sales&from=2026-12-11&to=2026-12-11")).Content.ReadAsByteArrayAsync());
        using XLWorkbook empty = ReportFileReader.ReadExcel(
            await (await shopkeeper.GetAsync("/api/reports/export?format=xlsx&report=payments&from=2020-01-01&to=2020-01-31")).Content.ReadAsByteArrayAsync());

        IXLWorksheet sales = lastDay.Worksheet("Sales");
        Assert.Equal(["Summary", "Sales"], lastDay.Worksheets.Select(w => w.Name));
        Assert.Equal(3, ReportFileReader.FindRow(sales, "Total")); // header + 1 sale
        Assert.Equal(30.00m, ReportFileReader.Money(sales.Cell(3, 5)));
        IXLWorksheet payments = empty.Worksheet("Payments");
        Assert.StartsWith("Cash", payments.Cell(2, 1).GetString(), StringComparison.Ordinal);
        Assert.Equal(0m, ReportFileReader.Money(payments.Cell(ReportFileReader.FindRow(payments, "Total"), 5)));

        (_, string emptyPdf) = ReportFileReader.ReadPdf(
            await (await shopkeeper.GetAsync("/api/reports/export?format=pdf&report=sales&from=2020-01-01&to=2020-01-31")).Content.ReadAsByteArrayAsync());
        Assert.Contains("No records.", emptyPdf, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("format=pdf&report=sales", "application/pdf")]
    [InlineData("format=pdf&report=payments", "application/pdf")]
    [InlineData("format=pdf&report=outstanding", "application/pdf")]
    [InlineData("format=pdf&report=overdue", "application/pdf")]
    [InlineData("format=xlsx&report=outstanding", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [InlineData("format=XLSX&report=Overdue", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task Every_report_can_be_exported(string query, string contentType)
    {
        using HttpClient shopkeeper = await SeededShopkeeperAsync();

        HttpResponseMessage response = await shopkeeper.GetAsync($"/api/reports/export?{query}&{Range}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        byte[] content = await response.Content.ReadAsByteArrayAsync();
        if (contentType == "application/pdf")
        {
            Assert.True(ReportFileReader.ReadPdf(content).Pages >= 1);
        }
        else
        {
            using XLWorkbook workbook = ReportFileReader.ReadExcel(content);
            Assert.Equal(2, workbook.Worksheets.Count);
        }
    }

    [Theory]
    [InlineData("format=pdf&from=2026-12-10&to=2026-12-01")]
    [InlineData("format=doc")]
    [InlineData("report=sales")]
    [InlineData("format=pdf&report=inventory")]
    [InlineData("format=pdf&report=99")]
    [InlineData("format=7")]
    [InlineData("format=pdf&from=not-a-date")]
    public async Task Invalid_export_requests_return_400(string query)
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(_factory);

        Assert.Equal(HttpStatusCode.BadRequest, (await shopkeeper.GetAsync($"/api/reports/export?{query}")).StatusCode);
    }

    [Fact]
    public async Task Only_the_shopkeeper_can_export_or_read_report_details()
    {
        using HttpClient staff = await _factory.CreateClientAsAsync(UserRoles.Staff);
        using HttpClient customer = await _factory.CreateClientAsAsync(UserRoles.Customer);
        using HttpClient admin = _factory.CreateClient(await _factory.LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword));
        using HttpClient anonymous = _factory.CreateClient();

        foreach (string url in new[] { "/api/reports/export?format=pdf", "/api/reports/export?format=xlsx", "/api/reports/details" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(url)).StatusCode);
        }
    }

    /// <summary>
    /// Same data as the summary report test: on day 1, A buys 100.13 and B buys 50.00 (B pays 50 cash); on day 11,
    /// A buys 30.00 and pays 40.13 by UPI. As of day 11, A owes 90.00 of which 60.00 is overdue.
    /// </summary>
    private async Task<HttpClient> SeededShopkeeperAsync()
    {
        HttpClient shopkeeper = await TestApi.ShopkeeperAsync(_factory);
        await SeedLock.WaitAsync();
        try
        {
            if (Seeded.Add(_factory))
            {
                // The host starts with an initialized shop named "Test Shop" (ShopMateApiFactory).
                _factory.Clock.Now = new DateTimeOffset(2026, 12, 1, 6, 30, 0, TimeSpan.Zero);
                int product = await TestApi.CreateProductAsync(shopkeeper, 0.50m, "KG");
                int a = await TestApi.CreateCustomerAsync(shopkeeper, 1000m, "Amit Sharma");
                int b = await TestApi.CreateCustomerAsync(shopkeeper, 1000m, "Priya Singh");
                await TestApi.RecordSaleOkAsync(shopkeeper, a, (product, 200.25m));
                await TestApi.RecordSaleOkAsync(shopkeeper, b, (product, 100m));
                await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, b, 50m, "CASH"));
                _factory.Clock.AdvanceDays(10);
                await TestApi.RecordSaleOkAsync(shopkeeper, a, (product, 60m));
                await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, a, 40.13m, "UPI"));
            }
        }
        finally
        {
            SeedLock.Release();
        }

        _factory.Clock.Now = new DateTimeOffset(2026, 12, 11, 6, 30, 0, TimeSpan.Zero);
        return shopkeeper;
    }
}
