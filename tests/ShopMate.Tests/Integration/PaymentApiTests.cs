using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Data.Database;

namespace ShopMate.Tests.Integration;

public class PaymentApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    [Fact]
    public async Task Payments_are_allocated_fifo_across_sales_with_partial_and_full_payment()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 1000m);
        int product = await TestApi.CreateProductAsync(shopkeeper, 10m, "PIECE");
        int s1 = await SaleAsync(shopkeeper, customerId, product, 10m); // 100
        int s2 = await SaleAsync(shopkeeper, customerId, product, 5m);  // 50
        int s3 = await SaleAsync(shopkeeper, customerId, product, 3m);  // 30

        JsonElement first = await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 120m, "UPI"));

        Assert.Equal(60m, first.GetProperty("outstandingAfterPayment").GetDecimal());
        Assert.Equal("Payment recorded successfully", first.GetProperty("message").GetString());
        Assert.Equal("UPI", first.GetProperty("method").GetString());
        Assert.Equal([(s1, 100m), (s2, 20m)], Allocations(first));
        Assert.Equal(("PAID", 0m), await SaleStateAsync(shopkeeper, s1));
        Assert.Equal(("PARTIALLY_PAID", 30m), await SaleStateAsync(shopkeeper, s2));
        Assert.Equal(("UNPAID", 30m), await SaleStateAsync(shopkeeper, s3));

        JsonElement second = await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 60m, "CASH"));

        Assert.Equal(0m, second.GetProperty("outstandingAfterPayment").GetDecimal());
        Assert.Equal([(s2, 30m), (s3, 30m)], Allocations(second));
        Assert.Equal(("PAID", 0m), await SaleStateAsync(shopkeeper, s2));
        Assert.Equal(("PAID", 0m), await SaleStateAsync(shopkeeper, s3));
        JsonElement customer = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}");
        Assert.Equal(0m, customer.GetProperty("outstanding").GetDecimal());
        Assert.Equal(1000m, customer.GetProperty("availableCredit").GetDecimal());
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Fifo_order_is_by_sale_date_first_then_sale_id()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 1000m);
        int product = await TestApi.CreateProductAsync(shopkeeper, 10m, "PIECE");
        int newerId = await SaleAsync(shopkeeper, customerId, product, 5m); // today, lower id

        // An older sale with a higher id (for example entered later), inserted directly with a consistent balance.
        int olderId;
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
            CreditSale older = new(customerId, TestClock.StartDate.AddDays(-3), 1, DateTime.UtcNow) { TotalAmount = 40m };
            db.CreditSales.Add(older);
            (await db.Customers.SingleAsync(c => c.Id == customerId)).Charge(40m, DateTime.UtcNow);
            await db.SaveChangesAsync();
            olderId = older.Id;
        }

        Assert.True(olderId > newerId);
        JsonElement payment = await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 45m));

        Assert.Equal([(olderId, 40m), (newerId, 5m)], Allocations(payment));
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Payment_exceeding_the_outstanding_balance_is_rejected()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int product = await TestApi.CreateProductAsync(shopkeeper, 50m, "PIECE");
        await SaleAsync(shopkeeper, customerId, product, 1m);

        HttpResponseMessage response = await TestApi.RecordPaymentAsync(shopkeeper, customerId, 50.01m);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("exceeds the outstanding balance of 50.00", await TestApi.DetailAsync(response), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Created, (await TestApi.RecordPaymentAsync(shopkeeper, customerId, 50m)).StatusCode);
        HttpResponseMessage nothingOwed = await TestApi.RecordPaymentAsync(shopkeeper, customerId, 1m);
        Assert.Equal(HttpStatusCode.BadRequest, nothingOwed.StatusCode);
        Assert.Contains("no outstanding balance", await TestApi.DetailAsync(nothingOwed), StringComparison.Ordinal);
        await factory.AssertFinancialConsistencyAsync();
    }

    [Theory]
    [InlineData("0", "CASH", null)]
    [InlineData("-10", "CASH", null)]
    [InlineData("10.555", "CASH", null)]
    [InlineData("10", "CARD", null)]
    [InlineData("10", "CASH", "2099-01-01")]
    public async Task Invalid_payments_are_rejected(string amount, string method, string? date)
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        await SaleAsync(shopkeeper, customerId, product, 1m);
        string dateJson = date is null ? "null" : $"\"{date}\"";

        HttpResponseMessage response = await TestApi.PostJsonAsync(shopkeeper, "/api/payments",
            $"{{\"customerId\":{customerId},\"amount\":{amount},\"method\":\"{method}\",\"paymentDate\":{dateJson}}}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement customer = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}");
        Assert.Equal(100m, customer.GetProperty("outstanding").GetDecimal());
    }

    [Fact]
    public async Task Payment_date_defaults_to_today_and_may_be_any_past_date()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            // A purchase made 3 days ago, inserted directly with a consistent balance.
            ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
            db.CreditSales.Add(new CreditSale(customerId, TestClock.StartDate.AddDays(-3), 1, DateTime.UtcNow) { TotalAmount = 40m });
            (await db.Customers.SingleAsync(c => c.Id == customerId)).Charge(40m, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        await SaleAsync(shopkeeper, customerId, product, 1m); // today, 100.00

        string fiveDaysAgo = TestApi.Date(TestClock.StartDate.AddDays(-5));
        // Dated before both purchases (3 days ago and today): accepted, and FIFO settles the old purchase (40.00) first.
        JsonElement earlier = await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 50m, "UPI", fiveDaysAgo));
        JsonElement today = await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 20m));

        Assert.Equal(fiveDaysAgo, earlier.GetProperty("paymentDate").GetString());
        Assert.Equal([40m, 10m], earlier.GetProperty("allocations").EnumerateArray().Select(a => a.GetProperty("amount").GetDecimal()));
        Assert.Equal(TestApi.Date(TestClock.StartDate), today.GetProperty("paymentDate").GetString());
        Assert.Equal(70m, today.GetProperty("outstandingAfterPayment").GetDecimal());
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Only_the_shopkeeper_can_record_payments()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        (int customerId, HttpClient customer) = await TestApi.CreateCustomerWithLoginAsync(factory, shopkeeper);
        await SaleAsync(shopkeeper, customerId, product, 1m);
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        using HttpClient admin = factory.CreateClient(await factory.LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword));
        using HttpClient anonymous = factory.CreateClient();

        using (customer)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await TestApi.RecordPaymentAsync(staff, customerId, 10m)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await TestApi.RecordPaymentAsync(customer, customerId, 10m)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await TestApi.RecordPaymentAsync(admin, customerId, 10m)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await TestApi.RecordPaymentAsync(anonymous, customerId, 10m)).StatusCode);
        }

        JsonElement state = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}");
        Assert.Equal(100m, state.GetProperty("outstanding").GetDecimal());
    }

    [Fact]
    public async Task Payment_creates_allocations_notification_and_audit_entry()
    {
        TestUser shopkeeperUser = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        using HttpClient shopkeeper = factory.CreateClient(await factory.LoginAsync(shopkeeperUser.Email, shopkeeperUser.Password));
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        int saleId = await SaleAsync(shopkeeper, customerId, product, 1m);

        int paymentId = (await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 40m, "UPI")))
            .GetProperty("paymentId").GetInt32();

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Payment payment = await db.Payments.SingleAsync(p => p.Id == paymentId);
        Assert.Equal(PaymentMethod.Upi, payment.Method);
        Assert.Equal(shopkeeperUser.Id, payment.RecordedByUserId);
        PaymentAllocation allocation = await db.PaymentAllocations.SingleAsync(a => a.PaymentId == paymentId);
        Assert.Equal((saleId, customerId, 40m), (allocation.CreditSaleId, allocation.CustomerId, allocation.Amount));
        Notification notification = await db.Notifications.SingleAsync(n => n.PaymentId == paymentId);
        Assert.Equal(NotificationType.PaymentRecorded, notification.Type);
        Assert.Contains("Outstanding balance: 60.00", notification.Message, StringComparison.Ordinal);
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "Payment.Recorded" && a.EntityId == paymentId.ToString() && a.UserId == shopkeeperUser.Id));
    }

    [Fact]
    public async Task Payments_for_blocked_customers_are_accepted()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        await SaleAsync(shopkeeper, customerId, product, 1m);
        await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/status", new { status = "BLOCKED" });

        Assert.Equal(HttpStatusCode.Created, (await TestApi.RecordPaymentAsync(shopkeeper, customerId, 100m)).StatusCode);
    }

    private static async Task<int> SaleAsync(HttpClient client, int customerId, int productId, decimal quantity)
    {
        return (await TestApi.RecordSaleOkAsync(client, customerId, (productId, quantity))).GetProperty("saleId").GetInt32();
    }

    private static (int SaleId, decimal Amount)[] Allocations(JsonElement payment)
    {
        return payment.GetProperty("allocations").EnumerateArray()
            .Select(a => (a.GetProperty("saleId").GetInt32(), a.GetProperty("amount").GetDecimal()))
            .ToArray();
    }

    private static async Task<(string Status, decimal Outstanding)> SaleStateAsync(HttpClient client, int saleId)
    {
        JsonElement sale = await client.GetFromJsonAsync<JsonElement>($"/api/sales/{saleId}");
        return (sale.GetProperty("status").GetString()!, sale.GetProperty("outstandingAmount").GetDecimal());
    }
}
