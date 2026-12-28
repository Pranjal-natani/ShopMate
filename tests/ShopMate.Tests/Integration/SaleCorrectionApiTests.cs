using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Data.Database;

using static ShopMate.Tests.Integration.FinancialApi;

namespace ShopMate.Tests.Integration;

public class SaleCorrectionApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    [Fact]
    public async Task Correcting_an_unpaid_sale_updates_totals_balance_history_notification_and_audit()
    {
        TestUser shopkeeperUser = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        using HttpClient shopkeeper = factory.CreateClient(await factory.LoginAsync(shopkeeperUser.Email, shopkeeperUser.Password));
        (int customerId, HttpClient customer) = await TestApi.CreateCustomerWithLoginAsync(factory, shopkeeper, 10000m);
        int rice = await TestApi.CreateProductAsync(shopkeeper, 100m, "KG", "Rice " + Guid.NewGuid().ToString("N")[..6]);
        int saleId = await SaleAsync(shopkeeper, customerId, rice, 50m); // 5000.00 instead of 500.00
        JsonElement original = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/sales/{saleId}");

        JsonElement result = await CorrectSaleOkAsync(shopkeeper, saleId, 0, "Entered 50 kg instead of 5 kg", (rice, 5m, null));

        Assert.Equal((5000m, 500m), (result.GetProperty("previousTotal").GetDecimal(), result.GetProperty("newTotal").GetDecimal()));
        Assert.Equal((500m, 9500m), (result.GetProperty("customerOutstanding").GetDecimal(), result.GetProperty("customerAvailableCredit").GetDecimal()));
        Assert.Equal("Sale corrected successfully", result.GetProperty("message").GetString());
        JsonElement sale = result.GetProperty("sale");
        Assert.Equal((500m, "UNPAID", 1), (sale.GetProperty("totalAmount").GetDecimal(), sale.GetProperty("status").GetString(), sale.GetProperty("correctionCount").GetInt32()));
        // The sale keeps its date, due date and customer.
        Assert.Equal(original.GetProperty("saleDate").GetString(), sale.GetProperty("saleDate").GetString());
        Assert.Equal(original.GetProperty("dueDate").GetString(), sale.GetProperty("dueDate").GetString());
        Assert.Equal(500m, await OutstandingAsync(shopkeeper, customerId));

        JsonElement history = Assert.Single((await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/sales/{saleId}/corrections")).EnumerateArray());
        Assert.Equal("Entered 50 kg instead of 5 kg", history.GetProperty("reason").GetString());
        Assert.Equal((shopkeeperUser.Id, "Test Shopkeeper"), (history.GetProperty("correctedByUserId").GetInt32(), history.GetProperty("correctedByName").GetString()));
        JsonElement before = Assert.Single(history.GetProperty("previousItems").EnumerateArray());
        JsonElement after = Assert.Single(history.GetProperty("newItems").EnumerateArray());
        Assert.Equal((50m, 100m, 5000m, "KG"), (before.GetProperty("quantity").GetDecimal(), before.GetProperty("unitPrice").GetDecimal(), before.GetProperty("lineTotal").GetDecimal(), before.GetProperty("unit").GetString()));
        Assert.Equal((5m, 100m, 500m), (after.GetProperty("quantity").GetDecimal(), after.GetProperty("unitPrice").GetDecimal(), after.GetProperty("lineTotal").GetDecimal()));
        Assert.StartsWith("Rice ", before.GetProperty("productName").GetString(), StringComparison.Ordinal);

        using (customer)
        {
            JsonElement[] notifications = (await customer.GetFromJsonAsync<JsonElement>("/api/notifications")).EnumerateArray().ToArray();
            JsonElement corrected = Assert.Single(notifications, n => n.GetProperty("type").GetString() == "SALE_CORRECTED");
            Assert.Equal(saleId, corrected.GetProperty("saleId").GetInt32());
            Assert.Contains("total changed from 5000.00 to 500.00", corrected.GetProperty("message").GetString(), StringComparison.Ordinal);
        }

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        AuditLog audit = await db.AuditLogs.SingleAsync(a => a.Action == "CreditSale.Corrected" && a.EntityId == saleId.ToString());
        Assert.Equal(shopkeeperUser.Id, audit.UserId);
        Assert.Contains("Entered 50 kg instead of 5 kg", audit.Details, StringComparison.Ordinal);
        Assert.Contains("\"PreviousTotal\":5000", audit.Details, StringComparison.Ordinal);
        Assert.Contains("\"NewTotal\":500", audit.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("password", audit.Details, StringComparison.OrdinalIgnoreCase);
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task A_partially_paid_sale_can_be_corrected_but_never_below_the_amount_paid()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
        int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
        int saleId = await SaleAsync(shopkeeper, customerId, rice, 50m);
        await PaymentAsync(shopkeeper, customerId, 600m);

        HttpResponseMessage tooLow = await CorrectSaleAsync(shopkeeper, saleId, 0, "Wrong quantity", (rice, 5m, null));
        Assert.Equal(HttpStatusCode.BadRequest, tooLow.StatusCode);
        Assert.Contains("less than the 600.00 already paid", await TestApi.DetailAsync(tooLow), StringComparison.Ordinal);
        Assert.Equal(("PARTIALLY_PAID", 600m, 4400m, 5000m), await SaleStateAsync(shopkeeper, saleId));

        await CorrectSaleOkAsync(shopkeeper, saleId, 0, "Wrong quantity", (rice, 7m, null));
        Assert.Equal(("PARTIALLY_PAID", 600m, 100m, 700m), await SaleStateAsync(shopkeeper, saleId));
        Assert.Equal(100m, await OutstandingAsync(shopkeeper, customerId));

        // Exactly the paid amount settles the sale.
        await CorrectSaleOkAsync(shopkeeper, saleId, 1, "Price agreed at 600", (rice, 6m, null));
        Assert.Equal(("PAID", 600m, 0m, 600m), await SaleStateAsync(shopkeeper, saleId));
        Assert.Equal(0m, await OutstandingAsync(shopkeeper, customerId));
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task A_fully_paid_sale_is_rejected_until_its_payment_is_reversed()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
        int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
        int saleId = await SaleAsync(shopkeeper, customerId, rice, 5m);
        int paymentId = await PaymentAsync(shopkeeper, customerId, 500m);

        HttpResponseMessage rejected = await CorrectSaleAsync(shopkeeper, saleId, 0, "Wrong quantity", (rice, 4m, null));
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.Contains("Reverse the payment", await TestApi.DetailAsync(rejected), StringComparison.Ordinal);
        Assert.Equal(("PAID", 500m, 0m, 500m), await SaleStateAsync(shopkeeper, saleId));

        await ReversePaymentOkAsync(shopkeeper, paymentId, "Payment belonged to another sale");
        await CorrectSaleOkAsync(shopkeeper, saleId, 0, "Wrong quantity", (rice, 4m, null));
        Assert.Equal(("UNPAID", 0m, 400m, 400m), await SaleStateAsync(shopkeeper, saleId));
        Assert.Equal(400m, await OutstandingAsync(shopkeeper, customerId));
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Only_the_shopkeeper_can_correct_sales_or_read_the_history()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
        (int customerId, HttpClient customer) = await TestApi.CreateCustomerWithLoginAsync(factory, shopkeeper, 10000m);
        int saleId = await SaleAsync(shopkeeper, customerId, rice, 5m);
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        using HttpClient admin = factory.CreateClient(await factory.LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword));
        using HttpClient anonymous = factory.CreateClient();

        using (customer)
        {
            foreach (HttpClient client in new[] { staff, customer, admin })
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await CorrectSaleAsync(client, saleId, 0, "Mistake", (rice, 1m, null))).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/sales/{saleId}/corrections")).StatusCode);
            }

            Assert.Equal(HttpStatusCode.Unauthorized, (await CorrectSaleAsync(anonymous, saleId, 0, "Mistake", (rice, 1m, null))).StatusCode);
        }

        Assert.Equal(("UNPAID", 0m, 500m, 500m), await SaleStateAsync(shopkeeper, saleId));
        Assert.Equal(0, (await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/sales/{saleId}")).GetProperty("correctionCount").GetInt32());
    }

    [Fact]
    public async Task Old_lines_keep_their_snapshot_price_new_products_use_the_current_price_and_explicit_prices_are_kept()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
        string riceName = "Rice " + Guid.NewGuid().ToString("N")[..6];
        int rice = await TestApi.CreateProductAsync(shopkeeper, 100m, "KG", riceName);
        int oil = await TestApi.CreateProductAsync(shopkeeper, 200m, "LITRE");
        int saleId = await SaleAsync(shopkeeper, customerId, rice, 2m); // 200.00

        // The catalogue changes after the sale.
        Assert.Equal(HttpStatusCode.OK, (await shopkeeper.PutAsJsonAsync($"/api/products/{rice}", new { name = riceName + " Premium", sellingPrice = 150m, unit = "KG" })).StatusCode);

        JsonElement first = await CorrectSaleOkAsync(shopkeeper, saleId, 0, "Forgot the oil", (rice, 3m, null), (oil, 1.5m, null));
        JsonElement[] items = first.GetProperty("sale").GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal((riceName, 100m, 300m), (items[0].GetProperty("productName").GetString(), items[0].GetProperty("unitPrice").GetDecimal(), items[0].GetProperty("lineTotal").GetDecimal()));
        Assert.Equal((200m, 300m), (items[1].GetProperty("unitPrice").GetDecimal(), items[1].GetProperty("lineTotal").GetDecimal()));
        Assert.Equal(600m, first.GetProperty("newTotal").GetDecimal());

        JsonElement second = await CorrectSaleOkAsync(shopkeeper, saleId, 1, "Rice was sold at the agreed 90.00", (rice, 3m, 90m), (oil, 1.5m, null));
        Assert.Equal(570m, second.GetProperty("newTotal").GetDecimal());

        JsonElement[] history = (await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/sales/{saleId}/corrections")).EnumerateArray().ToArray();
        Assert.Equal(2, history.Length);
        Assert.Equal(100m, history[1].GetProperty("previousItems")[0].GetProperty("unitPrice").GetDecimal()); // original preserved
        Assert.Equal(90m, history[1].GetProperty("newItems")[0].GetProperty("unitPrice").GetDecimal());
        Assert.Equal(570m, await OutstandingAsync(shopkeeper, customerId));
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Removing_a_product_and_deactivated_products_are_handled_without_losing_history()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
        int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
        int oil = await TestApi.CreateProductAsync(shopkeeper, 200m, "LITRE");
        int saleId = (await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (rice, 1m), (oil, 1m))).GetProperty("saleId").GetInt32();
        await shopkeeper.PostAsync($"/api/products/{oil}/deactivate", null);

        // The deactivated product's line can still be corrected; the removed rice line disappears from the sale only.
        JsonElement result = await CorrectSaleOkAsync(shopkeeper, saleId, 0, "Customer returned the rice", (oil, 2m, null));
        Assert.Equal(400m, result.GetProperty("newTotal").GetDecimal());
        Assert.Single(result.GetProperty("sale").GetProperty("items").EnumerateArray());

        // A deactivated product cannot be added to a sale.
        int soap = await TestApi.CreateProductAsync(shopkeeper, 30m, "PIECE");
        await shopkeeper.PostAsync($"/api/products/{soap}/deactivate", null);
        Assert.Equal(HttpStatusCode.BadRequest, (await CorrectSaleAsync(shopkeeper, saleId, 1, "Add soap", (oil, 2m, null), (soap, 1m, null))).StatusCode);

        JsonElement history = Assert.Single((await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/sales/{saleId}/corrections")).EnumerateArray());
        Assert.Equal(2, history.GetProperty("previousItems").GetArrayLength());
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Invalid_corrections_are_rejected_and_change_nothing()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 1000m);
        int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
        int soap = await TestApi.CreateProductAsync(shopkeeper, 30m, "PIECE");
        int saleId = await SaleAsync(shopkeeper, customerId, rice, 5m); // 500.00 of 1000.00

        (HttpStatusCode Expected, HttpResponseMessage Response)[] cases =
        [
            (HttpStatusCode.BadRequest, await CorrectSaleAsync(shopkeeper, saleId, 0, null, (rice, 4m, null))),
            (HttpStatusCode.BadRequest, await CorrectSaleAsync(shopkeeper, saleId, 0, "   ", (rice, 4m, null))),
            (HttpStatusCode.BadRequest, await CorrectSaleAsync(shopkeeper, saleId, 0, new string('x', 501), (rice, 4m, null))),
            (HttpStatusCode.BadRequest, await CorrectSaleAsync(shopkeeper, saleId, 0, "No change", (rice, 5m, null))),
            (HttpStatusCode.BadRequest, await CorrectSaleAsync(shopkeeper, saleId, 0, "Zero", (rice, 0m, null))),
            (HttpStatusCode.BadRequest, await CorrectSaleAsync(shopkeeper, saleId, 0, "Negative", (rice, -1m, null))),
            (HttpStatusCode.BadRequest, await CorrectSaleAsync(shopkeeper, saleId, 0, "Half a piece", (rice, 5m, null), (soap, 0.5m, null))),
            (HttpStatusCode.BadRequest, await CorrectSaleAsync(shopkeeper, saleId, 0, "Free", (rice, 5m, 0m))),
            (HttpStatusCode.BadRequest, await CorrectSaleAsync(shopkeeper, saleId, 0, "Over the credit limit", (rice, 10.01m, null))),
            (HttpStatusCode.BadRequest, await CorrectSaleAsync(shopkeeper, saleId, 0, "No items")),
            (HttpStatusCode.Conflict, await CorrectSaleAsync(shopkeeper, saleId, 3, "Stale view", (rice, 4m, null))),
            (HttpStatusCode.NotFound, await CorrectSaleAsync(shopkeeper, 999_999, 0, "Unknown sale", (rice, 4m, null)))
        ];

        foreach ((HttpStatusCode expected, HttpResponseMessage response) in cases)
        {
            Assert.True(expected == response.StatusCode, $"Expected {expected}, got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        Assert.Equal(("UNPAID", 0m, 500m, 500m), await SaleStateAsync(shopkeeper, saleId));
        Assert.Equal(500m, await OutstandingAsync(shopkeeper, customerId));
        Assert.Empty((await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/sales/{saleId}/corrections")).EnumerateArray());

        // Increasing up to exactly the available credit is allowed.
        await CorrectSaleOkAsync(shopkeeper, saleId, 0, "Second bag", (rice, 10m, null));
        Assert.Equal(1000m, await OutstandingAsync(shopkeeper, customerId));
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task A_blocked_customer_s_sale_can_be_reduced_but_not_increased()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
        int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
        int saleId = await SaleAsync(shopkeeper, customerId, rice, 5m);
        await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/status", new { status = "BLOCKED" });

        Assert.Equal(HttpStatusCode.BadRequest, (await CorrectSaleAsync(shopkeeper, saleId, 0, "More rice", (rice, 6m, null))).StatusCode);
        await CorrectSaleOkAsync(shopkeeper, saleId, 0, "Less rice", (rice, 4m, null));
        Assert.Equal(400m, await OutstandingAsync(shopkeeper, customerId));
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Payments_after_a_correction_still_allocate_fifo_and_every_correction_notifies_the_customer()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        (int customerId, HttpClient customer) = await TestApi.CreateCustomerWithLoginAsync(factory, shopkeeper, 10000m);
        int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
        int first = await SaleAsync(shopkeeper, customerId, rice, 3m);  // 300.00
        int second = await SaleAsync(shopkeeper, customerId, rice, 2m); // 200.00

        await CorrectSaleOkAsync(shopkeeper, first, 0, "One bag less", (rice, 2m, null));   // 200.00
        await CorrectSaleOkAsync(shopkeeper, first, 1, "One bag more", (rice, 2.5m, null)); // 250.00
        JsonElement payment = await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 300m));

        Assert.Equal(
            [(first, 250m), (second, 50m)],
            payment.GetProperty("allocations").EnumerateArray().Select(a => (a.GetProperty("saleId").GetInt32(), a.GetProperty("amount").GetDecimal())).ToArray());
        Assert.Equal(150m, await OutstandingAsync(shopkeeper, customerId));

        using (customer)
        {
            JsonElement[] notifications = (await customer.GetFromJsonAsync<JsonElement>("/api/notifications")).EnumerateArray().ToArray();
            Assert.Equal(2, notifications.Count(n => n.GetProperty("type").GetString() == "SALE_CORRECTED" && n.GetProperty("saleId").GetInt32() == first));
            Assert.Equal(2, notifications.Count(n => n.GetProperty("type").GetString() == "SALE_RECORDED"));
        }

        await factory.AssertFinancialConsistencyAsync();
    }
}
