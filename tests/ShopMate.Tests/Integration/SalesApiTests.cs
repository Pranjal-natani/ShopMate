using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Auth;
using ShopMate.Business.Enums;
using ShopMate.Data.Database;

namespace ShopMate.Tests.Integration;

public class SalesApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    [Fact]
    public async Task Staff_records_a_multi_product_sale_with_decimal_quantities_and_backend_totals()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
        int rice = await TestApi.CreateProductAsync(shopkeeper, 65.00m, "KG");
        int soap = await TestApi.CreateProductAsync(shopkeeper, 30.00m, "PIECE");

        JsonElement sale = await TestApi.RecordSaleOkAsync(staff, customerId, (rice, 1.25m), (soap, 2m));

        Assert.Equal(141.25m, sale.GetProperty("totalAmount").GetDecimal());
        Assert.Equal("UNPAID", sale.GetProperty("status").GetString());
        DateOnly saleDate = DateOnly.Parse(sale.GetProperty("saleDate").GetString()!);
        Assert.Equal(TestClock.StartDate, saleDate); // today in the shop's time zone (Asia/Kolkata)
        Assert.Equal(saleDate.AddDays(7), DateOnly.Parse(sale.GetProperty("dueDate").GetString()!));
        Assert.Equal(141.25m, sale.GetProperty("customerOutstanding").GetDecimal());
        Assert.Equal(4858.75m, sale.GetProperty("customerAvailableCredit").GetDecimal());

        JsonElement[] items = sale.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, items.Length);
        JsonElement riceLine = items.Single(i => i.GetProperty("productId").GetInt32() == rice);
        Assert.Equal("KG", riceLine.GetProperty("unit").GetString());
        Assert.Equal(65.00m, riceLine.GetProperty("unitPrice").GetDecimal());
        Assert.Equal(1.25m, riceLine.GetProperty("quantity").GetDecimal());
        Assert.Equal(81.25m, riceLine.GetProperty("lineTotal").GetDecimal());
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Line_totals_are_rounded_to_two_decimals_away_from_zero()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int cheap = await TestApi.CreateProductAsync(shopkeeper, 1.00m, "KG");
        int other = await TestApi.CreateProductAsync(shopkeeper, 10.00m, "KG");

        JsonElement sale = await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (cheap, 0.125m), (other, 0.333m));

        Assert.Equal(3.46m, sale.GetProperty("totalAmount").GetDecimal()); // 0.13 + 3.33
    }

    [Fact]
    public async Task Prices_and_totals_sent_by_the_client_are_ignored()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int product = await TestApi.CreateProductAsync(shopkeeper, 65.00m);

        HttpResponseMessage response = await TestApi.PostJsonAsync(shopkeeper, "/api/sales",
            $"{{\"customerId\":{customerId},\"totalAmount\":1,\"dueDate\":\"2030-01-01\",\"items\":[{{\"productId\":{product},\"quantity\":2,\"unitPrice\":0.01,\"lineTotal\":0.02}}]}}");

        JsonElement sale = await TestApi.ReadCreatedAsync(response);
        Assert.Equal(130.00m, sale.GetProperty("totalAmount").GetDecimal());
        Assert.Equal(65.00m, sale.GetProperty("items")[0].GetProperty("unitPrice").GetDecimal());
        Assert.NotEqual("2030-01-01", sale.GetProperty("dueDate").GetString());
    }

    [Fact]
    public async Task Sale_over_available_credit_is_rejected_and_nothing_is_recorded()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 100m);
        int product = await TestApi.CreateProductAsync(shopkeeper, 60m, "PIECE");

        HttpResponseMessage response = await TestApi.RecordSaleAsync(shopkeeper, customerId, (product, 2m));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("exceeds the customer's available credit of 100.00", await TestApi.DetailAsync(response), StringComparison.Ordinal);
        JsonElement customer = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}");
        Assert.Equal(0m, customer.GetProperty("outstanding").GetDecimal());
        Assert.Empty((await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/sales?customerId={customerId}")).EnumerateArray());
    }

    [Fact]
    public async Task Sale_equal_to_available_credit_is_accepted_then_no_further_credit_is_allowed()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 120m);
        int product = await TestApi.CreateProductAsync(shopkeeper, 60m, "PIECE");

        JsonElement sale = await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (product, 2m));
        HttpResponseMessage next = await TestApi.RecordSaleAsync(shopkeeper, customerId, (product, 1m));

        Assert.Equal(0m, sale.GetProperty("customerAvailableCredit").GetDecimal());
        Assert.Equal(HttpStatusCode.BadRequest, next.StatusCode);
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Lowered_credit_limit_applies_to_the_next_sale()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 1000m);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (product, 5m));

        await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 400 });
        HttpResponseMessage rejected = await TestApi.RecordSaleAsync(shopkeeper, customerId, (product, 1m));

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Contains("-100.00", await TestApi.DetailAsync(rejected), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("BLOCKED", "blocked")]
    [InlineData("INACTIVE", "inactive")]
    public async Task Blocked_and_inactive_customers_cannot_buy_until_reactivated(string status, string expectedWord)
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int product = await TestApi.CreateProductAsync(shopkeeper, 10m);
        await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/status", new { status });

        HttpResponseMessage rejected = await TestApi.RecordSaleAsync(staff, customerId, (product, 1m));
        await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/status", new { status = "ACTIVE" });
        HttpResponseMessage accepted = await TestApi.RecordSaleAsync(staff, customerId, (product, 1m));

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Contains(expectedWord, await TestApi.DetailAsync(rejected), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
    }

    [Fact]
    public async Task Inactive_and_unknown_products_are_rejected()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int active = await TestApi.CreateProductAsync(shopkeeper, 10m);
        int inactive = await TestApi.CreateProductAsync(shopkeeper, 10m);
        await shopkeeper.PostAsync($"/api/products/{inactive}/deactivate", null);

        HttpResponseMessage withInactive = await TestApi.RecordSaleAsync(shopkeeper, customerId, (active, 1m), (inactive, 1m));
        HttpResponseMessage withUnknown = await TestApi.RecordSaleAsync(shopkeeper, customerId, (987654, 1m));

        Assert.Equal(HttpStatusCode.BadRequest, withInactive.StatusCode);
        Assert.Contains("no longer offered", await TestApi.DetailAsync(withInactive), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, withUnknown.StatusCode);
        Assert.Empty((await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/sales?customerId={customerId}")).EnumerateArray());
    }

    [Fact]
    public async Task Unknown_customer_returns_404()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int product = await TestApi.CreateProductAsync(shopkeeper, 10m);

        Assert.Equal(HttpStatusCode.NotFound, (await TestApi.RecordSaleAsync(shopkeeper, 987654, (product, 1m))).StatusCode);
    }

    [Theory]
    [InlineData("0", "KG")]
    [InlineData("-1", "KG")]
    [InlineData("1.2345", "KG")]
    [InlineData("1.5", "PIECE")]
    [InlineData("2.5", "PACKET")]
    [InlineData("0.001", "KG")] // line total rounds to 0.00
    public async Task Invalid_quantities_are_rejected(string quantity, string unit)
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int product = await TestApi.CreateProductAsync(shopkeeper, 1.00m, unit);

        HttpResponseMessage response = await TestApi.PostJsonAsync(shopkeeper, "/api/sales",
            $"{{\"customerId\":{customerId},\"items\":[{{\"productId\":{product},\"quantity\":{quantity}}}]}}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("{\"customerId\":1,\"items\":[]}")]
    [InlineData("{\"customerId\":1}")]
    [InlineData("{\"items\":[{\"productId\":1,\"quantity\":1}]}")]
    [InlineData("{\"customerId\":1,\"items\":[{\"productId\":1}]}")]
    public async Task Malformed_sale_requests_are_rejected(string json)
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);

        Assert.Equal(HttpStatusCode.BadRequest, (await TestApi.PostJsonAsync(shopkeeper, "/api/sales", json)).StatusCode);
    }

    [Fact]
    public async Task Decimal_quantities_of_loose_goods_are_sold_by_weight_and_volume()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
        int sugar = await TestApi.CreateProductAsync(shopkeeper, 48.50m, "KG");
        int oil = await TestApi.CreateProductAsync(shopkeeper, 160.00m, "LITRE");
        int flour = await TestApi.CreateProductAsync(shopkeeper, 0.04m, "GRAM");

        JsonElement sale = await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (sugar, 1.5m), (oil, 2.5m), (flour, 750m));

        Dictionary<int, JsonElement> items = sale.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("productId").GetInt32());
        Assert.Equal((1.5m, "KG", 72.75m), (items[sugar].GetProperty("quantity").GetDecimal(), items[sugar].GetProperty("unit").GetString(), items[sugar].GetProperty("lineTotal").GetDecimal()));
        Assert.Equal((2.5m, "LITRE", 400.00m), (items[oil].GetProperty("quantity").GetDecimal(), items[oil].GetProperty("unit").GetString(), items[oil].GetProperty("lineTotal").GetDecimal()));
        Assert.Equal((750m, "GRAM", 30.00m), (items[flour].GetProperty("quantity").GetDecimal(), items[flour].GetProperty("unit").GetString(), items[flour].GetProperty("lineTotal").GetDecimal()));
        Assert.Equal(502.75m, sale.GetProperty("totalAmount").GetDecimal());
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task The_same_product_twice_in_one_sale_is_rejected()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int product = await TestApi.CreateProductAsync(shopkeeper, 10m);

        HttpResponseMessage response = await TestApi.RecordSaleAsync(shopkeeper, customerId, (product, 1m), (product, 2m));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Earlier_sale_keeps_its_price_after_the_product_price_changes()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        string name = "Price Snapshot " + Guid.NewGuid().ToString("N")[..6];
        int product = await TestApi.CreateProductAsync(shopkeeper, 50m, "PACKET", name);
        int saleId = (await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (product, 1m))).GetProperty("saleId").GetInt32();

        await shopkeeper.PutAsJsonAsync($"/api/products/{product}", new { name = name + " Renamed", sellingPrice = 75, unit = "KG" });
        JsonElement sale = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/sales/{saleId}");

        JsonElement item = sale.GetProperty("items")[0];
        Assert.Equal(50m, item.GetProperty("unitPrice").GetDecimal());
        Assert.Equal(name, item.GetProperty("productName").GetString());
        Assert.Equal("PACKET", item.GetProperty("unit").GetString());
        Assert.Equal(50m, sale.GetProperty("totalAmount").GetDecimal());
    }

    [Fact]
    public async Task Customers_cannot_record_sales_and_see_only_their_own_sales()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int product = await TestApi.CreateProductAsync(shopkeeper, 10m);
        (int ownId, HttpClient customer) = await TestApi.CreateCustomerWithLoginAsync(factory, shopkeeper);
        int otherId = await TestApi.CreateCustomerAsync(shopkeeper);
        int ownSale = (await TestApi.RecordSaleOkAsync(shopkeeper, ownId, (product, 1m))).GetProperty("saleId").GetInt32();
        int otherSale = (await TestApi.RecordSaleOkAsync(shopkeeper, otherId, (product, 1m))).GetProperty("saleId").GetInt32();

        using (customer)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await TestApi.RecordSaleAsync(customer, ownId, (product, 1m))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync($"/api/sales/{ownSale}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await customer.GetAsync($"/api/sales/{otherSale}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/sales")).StatusCode);
        }

        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"/api/sales/{otherSale}")).StatusCode);
        JsonElement list = await staff.GetFromJsonAsync<JsonElement>($"/api/sales?customerId={ownId}");
        Assert.Equal(ownSale, Assert.Single(list.EnumerateArray()).GetProperty("saleId").GetInt32());
    }

    [Fact]
    public async Task Sale_creates_a_customer_notification_and_an_audit_entry()
    {
        TestUser staffUser = await factory.CreateUserAsync(UserRoles.Staff);
        using HttpClient staff = factory.CreateClient(await factory.LoginAsync(staffUser.Email, staffUser.Password));
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int product = await TestApi.CreateProductAsync(shopkeeper, 10m);

        int saleId = (await TestApi.RecordSaleOkAsync(staff, customerId, (product, 3m))).GetProperty("saleId").GetInt32();

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        var notification = await db.Notifications.SingleAsync(n => n.CreditSaleId == saleId);
        Assert.Equal(NotificationType.SaleRecorded, notification.Type);
        Assert.Equal(customerId, notification.CustomerId);
        Assert.Contains("30.00", notification.Message, StringComparison.Ordinal);
        var audit = await db.AuditLogs.SingleAsync(a => a.Action == "CreditSale.Created" && a.EntityId == saleId.ToString());
        Assert.Equal(staffUser.Id, audit.UserId);
    }
}
