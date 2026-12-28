using System.Net;
using System.Text.Json;

using ShopMate.Business.Auth;

namespace ShopMate.Tests.Integration;

/// <summary>Uses its own host (empty database) so that the totals are exact.</summary>
public class ReportApiTests : IClassFixture<ShopMateApiFactory>
{
    private readonly ShopMateApiFactory _factory;

    public ReportApiTests(ShopMateApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Summary_aggregates_sales_payments_outstanding_and_overdue_with_date_filtering()
    {
        _factory.Clock.Now = new DateTimeOffset(2026, 12, 1, 6, 30, 0, TimeSpan.Zero);
        DateOnly day0 = new(2026, 12, 1);
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(_factory);
        int product = await TestApi.CreateProductAsync(shopkeeper, 0.50m, "KG");
        int a = await TestApi.CreateCustomerAsync(shopkeeper, 1000m);
        int b = await TestApi.CreateCustomerAsync(shopkeeper, 1000m);

        await TestApi.RecordSaleOkAsync(shopkeeper, a, (product, 200.25m));   // 100.13 (100.125 rounded), due day 7
        await TestApi.RecordSaleOkAsync(shopkeeper, b, (product, 100m));      // 50.00
        await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, b, 50m, "CASH"));

        _factory.Clock.AdvanceDays(10);                                       // day 10
        await TestApi.RecordSaleOkAsync(shopkeeper, a, (product, 60m));       // 30.00, due day 17
        await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, a, 40.13m, "UPI"));  // FIFO: oldest sale of A

        JsonElement all = await SummaryAsync(shopkeeper, day0, day0.AddDays(10));
        Assert.Equal(180.13m, all.GetProperty("totalSales").GetDecimal());
        Assert.Equal(3, all.GetProperty("salesCount").GetInt32());
        Assert.Equal(90.13m, all.GetProperty("paymentsReceived").GetDecimal());
        Assert.Equal(2, all.GetProperty("paymentsCount").GetInt32());
        Assert.Equal(50m, all.GetProperty("cashReceived").GetDecimal());
        Assert.Equal(40.13m, all.GetProperty("upiReceived").GetDecimal());
        Assert.Equal(90.00m, all.GetProperty("totalOutstanding").GetDecimal());      // A: 60 + 30
        Assert.Equal(60.00m, all.GetProperty("overdueOutstanding").GetDecimal());    // A's first sale, due day 7
        Assert.Equal(1, all.GetProperty("overdueSalesCount").GetInt32());
        Assert.Equal(1, all.GetProperty("customersWithOverdue").GetInt32());
        Assert.Equal(TestApi.Date(day0.AddDays(10)), all.GetProperty("asOf").GetString());

        JsonElement lastDay = await SummaryAsync(shopkeeper, day0.AddDays(10), day0.AddDays(10));
        Assert.Equal(30.00m, lastDay.GetProperty("totalSales").GetDecimal());
        Assert.Equal(40.13m, lastDay.GetProperty("paymentsReceived").GetDecimal());
        Assert.Equal(90.00m, lastDay.GetProperty("totalOutstanding").GetDecimal()); // current, not period-bound

        JsonElement defaults = await TestApi.ReadOkAsync(await shopkeeper.GetAsync("/api/reports/summary"));
        Assert.Equal("2026-12-01", defaults.GetProperty("from").GetString());
        Assert.Equal("2026-12-11", defaults.GetProperty("to").GetString());

        await _factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Invalid_range_is_rejected_and_only_the_shopkeeper_can_see_reports()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(_factory);
        using HttpClient staff = await _factory.CreateClientAsAsync(UserRoles.Staff);
        using HttpClient customer = await _factory.CreateClientAsAsync(UserRoles.Customer);

        Assert.Equal(HttpStatusCode.BadRequest, (await shopkeeper.GetAsync("/api/reports/summary?from=2026-12-10&to=2026-12-01")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/reports/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/reports/summary")).StatusCode);
    }

    private static async Task<JsonElement> SummaryAsync(HttpClient client, DateOnly from, DateOnly to)
    {
        return await TestApi.ReadOkAsync(await client.GetAsync($"/api/reports/summary?from={TestApi.Date(from)}&to={TestApi.Date(to)}"));
    }
}
