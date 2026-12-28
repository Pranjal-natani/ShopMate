using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using ShopMate.Business.Auth;

namespace ShopMate.Tests.Integration;

public class LedgerApiTests : IClassFixture<ShopMateApiFactory>
{
    private readonly ShopMateApiFactory _factory;

    public LedgerApiTests(ShopMateApiFactory factory)
    {
        _factory = factory;
        _factory.Clock.Now = new DateTimeOffset(2026, 12, 20, 6, 30, 0, TimeSpan.Zero);
    }

    [Fact]
    public async Task Ledger_shows_purchases_payments_balances_and_fifo_allocations()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(_factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 500m);
        int rice = await TestApi.CreateProductAsync(shopkeeper, 65m, "KG");
        int soap = await TestApi.CreateProductAsync(shopkeeper, 30m, "PIECE");
        int s1 = (await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (rice, 2m), (soap, 1m))).GetProperty("saleId").GetInt32(); // 160
        int s2 = (await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (soap, 2m))).GetProperty("saleId").GetInt32();             // 60
        int paymentId = (await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 180m, "UPI")))
            .GetProperty("paymentId").GetInt32();

        JsonElement ledger = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/customers/{customerId}/ledger"));

        Assert.Equal(500m, ledger.GetProperty("creditLimit").GetDecimal());
        Assert.Equal(40m, ledger.GetProperty("outstanding").GetDecimal());
        Assert.Equal(460m, ledger.GetProperty("availableCredit").GetDecimal());
        Assert.Equal(0m, ledger.GetProperty("overdueAmount").GetDecimal());

        JsonElement[] purchases = ledger.GetProperty("purchases").EnumerateArray().ToArray();
        Assert.Equal([s1, s2], purchases.Select(p => p.GetProperty("saleId").GetInt32()));
        Assert.Equal(2, purchases[0].GetProperty("items").GetArrayLength());
        Assert.Equal(("PAID", 0m), (purchases[0].GetProperty("status").GetString(), purchases[0].GetProperty("outstandingAmount").GetDecimal()));
        Assert.Equal(("PARTIALLY_PAID", 40m), (purchases[1].GetProperty("status").GetString(), purchases[1].GetProperty("outstandingAmount").GetDecimal()));
        JsonElement allocationOnS2 = Assert.Single(purchases[1].GetProperty("allocations").EnumerateArray());
        Assert.Equal((paymentId, 20m, "UPI"), (allocationOnS2.GetProperty("paymentId").GetInt32(), allocationOnS2.GetProperty("amount").GetDecimal(), allocationOnS2.GetProperty("method").GetString()));

        JsonElement payment = Assert.Single(ledger.GetProperty("payments").EnumerateArray());
        Assert.Equal(180m, payment.GetProperty("amount").GetDecimal());
        Assert.Equal(
            [(s1, 160m), (s2, 20m)],
            payment.GetProperty("allocations").EnumerateArray().Select(a => (a.GetProperty("saleId").GetInt32(), a.GetProperty("amount").GetDecimal())).ToArray());
    }

    [Fact]
    public async Task Customers_see_only_their_own_ledger_and_staff_have_no_ledger_access()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(_factory);
        (int ownId, HttpClient customer) = await TestApi.CreateCustomerWithLoginAsync(_factory, shopkeeper);
        int otherId = await TestApi.CreateCustomerAsync(shopkeeper);
        using HttpClient staff = await _factory.CreateClientAsAsync(UserRoles.Staff);

        using (customer)
        {
            JsonElement me = await TestApi.ReadOkAsync(await customer.GetAsync("/api/customers/me"));
            Assert.Equal(ownId, me.GetProperty("customerId").GetInt32());
            Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync($"/api/customers/{ownId}/ledger")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync($"/api/customers/{ownId}/dues")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await customer.GetAsync($"/api/customers/{otherId}/ledger")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await customer.GetAsync($"/api/customers/{otherId}/dues")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync($"/api/customers/{otherId}/ledger")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync($"/api/customers/{otherId}/dues")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/customers/me")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await shopkeeper.GetAsync("/api/customers/987654/ledger")).StatusCode);
    }

    [Fact]
    public async Task Dues_move_from_upcoming_to_due_soon_to_overdue_based_on_the_stored_due_date()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(_factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        int open = (await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (product, 1m))).GetProperty("saleId").GetInt32();
        int paid = (await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (product, 1m))).GetProperty("saleId").GetInt32();
        // FIFO pays the older sale first, so pay both and sell again to keep one open sale.
        await TestApi.RecordPaymentAsync(shopkeeper, customerId, 200m);
        int stillOpen = (await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (product, 1m))).GetProperty("saleId").GetInt32();

        JsonElement day0 = await DuesAsync(shopkeeper, customerId);
        Assert.Equal(("PAID", 7), Due(day0, open));
        Assert.Equal(("PAID", 7), Due(day0, paid));
        Assert.Equal(("UPCOMING", 7), Due(day0, stillOpen));

        _factory.Clock.AdvanceDays(5);
        Assert.Equal(("DUE_SOON", 2), Due(await DuesAsync(shopkeeper, customerId), stillOpen));

        _factory.Clock.AdvanceDays(2); // the due date itself: still on time
        JsonElement dueDay = await DuesAsync(shopkeeper, customerId);
        Assert.Equal(("DUE_SOON", 0), Due(dueDay, stillOpen));
        Assert.Equal(0m, dueDay.GetProperty("overdueAmount").GetDecimal());

        _factory.Clock.AdvanceDays(1);
        JsonElement overdue = await DuesAsync(shopkeeper, customerId);
        Assert.Equal(("OVERDUE", -1), Due(overdue, stillOpen));
        Assert.Equal(100m, overdue.GetProperty("overdueAmount").GetDecimal());
        JsonElement ledger = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/customers/{customerId}/ledger"));
        Assert.Equal(100m, ledger.GetProperty("overdueAmount").GetDecimal());
        Assert.True(ledger.GetProperty("purchases").EnumerateArray().Single(p => p.GetProperty("saleId").GetInt32() == stillOpen).GetProperty("isOverdue").GetBoolean());
    }

    private static async Task<JsonElement> DuesAsync(HttpClient client, int customerId)
    {
        return await TestApi.ReadOkAsync(await client.GetAsync($"/api/customers/{customerId}/dues"));
    }

    private static (string DueStatus, int DaysUntilDue) Due(JsonElement dues, int saleId)
    {
        JsonElement sale = dues.GetProperty("sales").EnumerateArray().Single(s => s.GetProperty("saleId").GetInt32() == saleId);
        return (sale.GetProperty("dueStatus").GetString()!, sale.GetProperty("daysUntilDue").GetInt32());
    }
}
