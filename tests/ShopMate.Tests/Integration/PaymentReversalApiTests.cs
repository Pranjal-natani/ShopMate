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

public class PaymentReversalApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    [Fact]
    public async Task Reversing_a_payment_restores_the_sale_keeps_the_record_and_notifies_the_customer()
    {
        TestUser shopkeeperUser = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        using HttpClient shopkeeper = factory.CreateClient(await factory.LoginAsync(shopkeeperUser.Email, shopkeeperUser.Password));
        (int customerId, HttpClient customer) = await TestApi.CreateCustomerWithLoginAsync(factory, shopkeeper, 10000m);
        int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
        int saleId = await SaleAsync(shopkeeper, customerId, rice, 50m); // 5000.00
        int paymentId = await PaymentAsync(shopkeeper, customerId, 5000m, "UPI"); // meant to be 500.00
        Assert.Equal(("PAID", 5000m, 0m, 5000m), await SaleStateAsync(shopkeeper, saleId));

        JsonElement reversed = await ReversePaymentOkAsync(shopkeeper, paymentId, "Recorded 5000 instead of 500");

        Assert.Equal((paymentId, 5000m, "UPI"), (reversed.GetProperty("paymentId").GetInt32(), reversed.GetProperty("amount").GetDecimal(), reversed.GetProperty("method").GetString()));
        Assert.Equal("Recorded 5000 instead of 500", reversed.GetProperty("reversalReason").GetString());
        Assert.Equal(5000m, reversed.GetProperty("outstandingAfterReversal").GetDecimal());
        Assert.Equal("Payment reversed successfully", reversed.GetProperty("message").GetString());
        JsonElement restored = Assert.Single(reversed.GetProperty("restoredAllocations").EnumerateArray());
        Assert.Equal((saleId, 5000m, "UNPAID", 5000m), (restored.GetProperty("saleId").GetInt32(), restored.GetProperty("amount").GetDecimal(),
            restored.GetProperty("saleStatus").GetString(), restored.GetProperty("saleOutstanding").GetDecimal()));
        Assert.Equal(("UNPAID", 0m, 5000m, 5000m), await SaleStateAsync(shopkeeper, saleId));
        Assert.Equal(5000m, await OutstandingAsync(shopkeeper, customerId));

        // The sale still shows the reversed payment's allocation, marked reversed.
        JsonElement saleAllocation = Assert.Single((await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/sales/{saleId}")).GetProperty("allocations").EnumerateArray());
        Assert.True(saleAllocation.GetProperty("isReversed").GetBoolean());

        using (customer)
        {
            // The customer's ledger keeps the payment, clearly marked as reversed.
            JsonElement ledger = await customer.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}/ledger");
            JsonElement payment = Assert.Single(ledger.GetProperty("payments").EnumerateArray());
            Assert.Equal((paymentId, 5000m, true), (payment.GetProperty("paymentId").GetInt32(), payment.GetProperty("amount").GetDecimal(), payment.GetProperty("isReversed").GetBoolean()));
            Assert.Equal("Recorded 5000 instead of 500", payment.GetProperty("reversalReason").GetString());
            Assert.EndsWith("Z", payment.GetProperty("reversedAt").GetString(), StringComparison.Ordinal);
            Assert.Single(payment.GetProperty("allocations").EnumerateArray());
            Assert.Equal(5000m, ledger.GetProperty("outstanding").GetDecimal());

            JsonElement[] notifications = (await customer.GetFromJsonAsync<JsonElement>("/api/notifications")).EnumerateArray().ToArray();
            JsonElement note = Assert.Single(notifications, n => n.GetProperty("type").GetString() == "PAYMENT_REVERSED");
            Assert.Equal(paymentId, note.GetProperty("paymentId").GetInt32());
            Assert.Contains("was reversed", note.GetProperty("message").GetString(), StringComparison.Ordinal);
            Assert.Single(notifications, n => n.GetProperty("type").GetString() == "PAYMENT_RECORDED"); // original kept
        }

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Payment stored = await db.Payments.Include(p => p.Allocations).SingleAsync(p => p.Id == paymentId);
        Assert.Equal((5000m, shopkeeperUser.Id, 1), (stored.Amount, stored.ReversedByUserId!.Value, stored.Allocations.Count));
        AuditLog audit = await db.AuditLogs.SingleAsync(a => a.Action == "Payment.Reversed" && a.EntityId == paymentId.ToString());
        Assert.Equal(shopkeeperUser.Id, audit.UserId);
        Assert.Contains("Recorded 5000 instead of 500", audit.Details, StringComparison.Ordinal);
        Assert.Contains("\"OutstandingBefore\":0", audit.Details, StringComparison.Ordinal);
        Assert.Contains("\"OutstandingAfter\":5000", audit.Details, StringComparison.Ordinal);
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Reversing_a_payment_allocated_across_several_sales_restores_each_sale_and_the_correct_payment_is_allocated_fifo()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        int s1 = await SaleAsync(shopkeeper, customerId, product, 3m); // 300
        int s2 = await SaleAsync(shopkeeper, customerId, product, 6m); // 600
        int s3 = await SaleAsync(shopkeeper, customerId, product, 9m); // 900
        int wrong = await PaymentAsync(shopkeeper, customerId, 1000m); // 300 + 600 + 100
        Assert.Equal(("PARTIALLY_PAID", 100m, 800m, 900m), await SaleStateAsync(shopkeeper, s3));

        JsonElement reversed = await ReversePaymentOkAsync(shopkeeper, wrong, "Should have been 100");

        Assert.Equal(
            [(s1, 300m, "UNPAID"), (s2, 600m, "UNPAID"), (s3, 100m, "UNPAID")],
            reversed.GetProperty("restoredAllocations").EnumerateArray()
                .Select(a => (a.GetProperty("saleId").GetInt32(), a.GetProperty("amount").GetDecimal(), a.GetProperty("saleStatus").GetString()!))
                .ToArray());
        Assert.Equal(1800m, await OutstandingAsync(shopkeeper, customerId));
        await factory.AssertFinancialConsistencyAsync();

        // The correct payment is recorded separately and allocated oldest sale first, as always.
        JsonElement correct = await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 100m, "UPI"));
        Assert.Equal([(s1, 100m)], correct.GetProperty("allocations").EnumerateArray().Select(a => (a.GetProperty("saleId").GetInt32(), a.GetProperty("amount").GetDecimal())).ToArray());
        Assert.Equal(1700m, correct.GetProperty("outstandingAfterPayment").GetDecimal());
        Assert.Equal(("PARTIALLY_PAID", 100m, 200m, 300m), await SaleStateAsync(shopkeeper, s1));
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Reversing_an_older_payment_does_not_reallocate_later_payments()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        int s1 = await SaleAsync(shopkeeper, customerId, product, 1m); // 100
        int s2 = await SaleAsync(shopkeeper, customerId, product, 1m); // 100
        int p1 = await PaymentAsync(shopkeeper, customerId, 100m);     // pays s1
        int p2 = await PaymentAsync(shopkeeper, customerId, 50m);      // pays half of s2

        await ReversePaymentOkAsync(shopkeeper, p1, "Cheque bounced");

        Assert.Equal(("UNPAID", 0m, 100m, 100m), await SaleStateAsync(shopkeeper, s1));
        Assert.Equal(("PARTIALLY_PAID", 50m, 50m, 100m), await SaleStateAsync(shopkeeper, s2)); // p2 untouched
        JsonElement ledger = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}/ledger");
        JsonElement[] payments = ledger.GetProperty("payments").EnumerateArray().ToArray();
        Assert.Equal([(p1, true), (p2, false)], payments.Select(p => (p.GetProperty("paymentId").GetInt32(), p.GetProperty("isReversed").GetBoolean())).ToArray());

        // The next payment settles the reopened oldest sale first.
        JsonElement next = await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 120m));
        Assert.Equal([(s1, 100m), (s2, 20m)], next.GetProperty("allocations").EnumerateArray().Select(a => (a.GetProperty("saleId").GetInt32(), a.GetProperty("amount").GetDecimal())).ToArray());
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task A_payment_cannot_be_reversed_twice()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        await SaleAsync(shopkeeper, customerId, product, 2m);
        int paymentId = await PaymentAsync(shopkeeper, customerId, 150m);
        await ReversePaymentOkAsync(shopkeeper, paymentId, "Wrong amount");

        HttpResponseMessage again = await ReversePaymentAsync(shopkeeper, paymentId, "Wrong amount");

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Contains("already been reversed", await TestApi.DetailAsync(again), StringComparison.Ordinal);
        Assert.Equal(200m, await OutstandingAsync(shopkeeper, customerId)); // restored once, not twice
        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Assert.Equal(1, await db.Notifications.CountAsync(n => n.PaymentId == paymentId && n.Type == Business.Enums.NotificationType.PaymentReversed));
        Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.Action == "Payment.Reversed" && a.EntityId == paymentId.ToString()));
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Only_the_shopkeeper_can_reverse_payments()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        (int customerId, HttpClient customer) = await TestApi.CreateCustomerWithLoginAsync(factory, shopkeeper, 10000m);
        await SaleAsync(shopkeeper, customerId, product, 1m);
        int paymentId = await PaymentAsync(shopkeeper, customerId, 60m);
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        using HttpClient admin = factory.CreateClient(await factory.LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword));
        using HttpClient anonymous = factory.CreateClient();

        using (customer)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await ReversePaymentAsync(staff, paymentId, "Mistake")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await ReversePaymentAsync(customer, paymentId, "Mistake")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await ReversePaymentAsync(admin, paymentId, "Mistake")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await ReversePaymentAsync(anonymous, paymentId, "Mistake")).StatusCode);
        }

        Assert.Equal(40m, await OutstandingAsync(shopkeeper, customerId));
        await factory.AssertFinancialConsistencyAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_reversal_reason_is_required(string? reason)
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        await SaleAsync(shopkeeper, customerId, product, 1m);
        int paymentId = await PaymentAsync(shopkeeper, customerId, 60m);

        Assert.Equal(HttpStatusCode.BadRequest, (await ReversePaymentAsync(shopkeeper, paymentId, reason)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReversePaymentAsync(shopkeeper, paymentId, new string('x', 501))).StatusCode);

        Assert.Equal(40m, await OutstandingAsync(shopkeeper, customerId));
        JsonElement ledger = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}/ledger");
        Assert.False(ledger.GetProperty("payments")[0].GetProperty("isReversed").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await ReversePaymentAsync(shopkeeper, 999_999, "Unknown")).StatusCode);
    }

    [Fact]
    public async Task Reports_list_reversed_payments_but_never_count_them()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        await SaleAsync(shopkeeper, customerId, product, 10m);
        string range = $"from={TestApi.Date(TestClock.StartDate)}&to={TestApi.Date(TestClock.StartDate)}";
        JsonElement before = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/reports/summary?{range}");

        int kept = await PaymentAsync(shopkeeper, customerId, 200m, "CASH");
        int wrong = await PaymentAsync(shopkeeper, customerId, 700m, "UPI");
        await ReversePaymentOkAsync(shopkeeper, wrong, "Duplicate entry");

        JsonElement summary = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/reports/summary?{range}");
        Assert.Equal(before.GetProperty("paymentsReceived").GetDecimal() + 200m, summary.GetProperty("paymentsReceived").GetDecimal());
        Assert.Equal(before.GetProperty("paymentsCount").GetInt32() + 1, summary.GetProperty("paymentsCount").GetInt32());
        Assert.Equal(before.GetProperty("upiReceived").GetDecimal(), summary.GetProperty("upiReceived").GetDecimal());

        JsonElement details = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/reports/details?{range}");
        JsonElement[] rows = details.GetProperty("payments").EnumerateArray().ToArray();
        Assert.False(rows.Single(r => r.GetProperty("paymentId").GetInt32() == kept).GetProperty("isReversed").GetBoolean());
        Assert.True(rows.Single(r => r.GetProperty("paymentId").GetInt32() == wrong).GetProperty("isReversed").GetBoolean());
        Assert.Equal(summary.GetProperty("paymentsReceived").GetDecimal(), details.GetProperty("paymentsTotal").GetDecimal());
        Assert.Equal(summary.GetProperty("upiReceived").GetDecimal(), details.GetProperty("upiTotal").GetDecimal());

        HttpResponseMessage pdf = await shopkeeper.GetAsync($"/api/reports/export?format=pdf&report=payments&{range}");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        string text = ReportFileReader.ReadPdf(await pdf.Content.ReadAsByteArrayAsync()).Text;
        Assert.Contains("(REVERSED)", text, StringComparison.Ordinal);
        Assert.Contains("not counted", text, StringComparison.Ordinal);
    }
}
