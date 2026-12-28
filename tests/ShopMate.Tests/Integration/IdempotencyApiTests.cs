using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Auth;
using ShopMate.Data.Database;

namespace ShopMate.Tests.Integration;

/// <summary>
/// Idempotency-Key behaviour through the API. Simultaneous duplicates rely on SQL Server's unique index and are
/// verified against SQL Server separately (the in-memory provider does not enforce unique indexes).
/// </summary>
public class IdempotencyApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    [Fact]
    public async Task Repeated_sale_with_the_same_key_returns_the_original_and_records_once()
    {
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        (int customerId, int productId) = await SetupAsync();
        string key = Guid.NewGuid().ToString();
        object body = new { customerId, items = new[] { new { productId, quantity = 2 } } };

        HttpResponseMessage first = await PostAsync(staff, "/api/sales", body, key);
        HttpResponseMessage second = await PostAsync(staff, "/api/sales", body, key);

        JsonElement original = await TestApi.ReadCreatedAsync(first);
        JsonElement replay = await TestApi.ReadCreatedAsync(second);
        Assert.False(first.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal("true", Assert.Single(second.Headers.GetValues("Idempotent-Replayed")));
        Assert.Equal(original.GetProperty("saleId").GetInt32(), replay.GetProperty("saleId").GetInt32());
        Assert.Equal(original.GetProperty("totalAmount").GetDecimal(), replay.GetProperty("totalAmount").GetDecimal());
        Assert.Equal(original.GetProperty("dueDate").GetString(), replay.GetProperty("dueDate").GetString());
        Assert.Equal(1, replay.GetProperty("items").GetArrayLength());

        Assert.Equal(1, await CountAsync(db => db.CreditSales.CountAsync(s => s.CustomerId == customerId)));
        Assert.Equal(1, await CountAsync(db => db.Notifications.CountAsync(n => n.CustomerId == customerId)));
        Assert.Equal(200m, await OutstandingAsync(customerId)); // 2 x 100, charged once
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Same_sale_key_with_a_different_payload_or_caller_is_a_conflict()
    {
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        using HttpClient otherStaff = await factory.CreateClientAsAsync(UserRoles.Staff);
        (int customerId, int productId) = await SetupAsync();
        string key = Guid.NewGuid().ToString();
        await TestApi.ReadCreatedAsync(await PostAsync(staff, "/api/sales", Sale(customerId, productId, 1), key));

        HttpResponseMessage differentQuantity = await PostAsync(staff, "/api/sales", Sale(customerId, productId, 3), key);
        HttpResponseMessage differentUser = await PostAsync(otherStaff, "/api/sales", Sale(customerId, productId, 1), key);

        Assert.Equal(HttpStatusCode.Conflict, differentQuantity.StatusCode);
        Assert.Contains("Idempotency-Key was already used", await TestApi.DetailAsync(differentQuantity), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, differentUser.StatusCode);
        Assert.Equal(1, await CountAsync(db => db.CreditSales.CountAsync(s => s.CustomerId == customerId)));
        Assert.Equal(100m, await OutstandingAsync(customerId));
    }

    [Fact]
    public async Task Equivalent_payload_with_reordered_items_and_trailing_zeros_is_a_replay()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        (int customerId, int a) = await SetupAsync();
        int b = await TestApi.CreateProductAsync(shopkeeper, 10m, "KG");
        string key = Guid.NewGuid().ToString();

        HttpResponseMessage first = await PostRawAsync(shopkeeper, "/api/sales",
            $"{{\"customerId\":{customerId},\"items\":[{{\"productId\":{a},\"quantity\":1}},{{\"productId\":{b},\"quantity\":1.5}}]}}", key);
        HttpResponseMessage second = await PostRawAsync(shopkeeper, "/api/sales",
            $"{{\"customerId\":{customerId},\"items\":[{{\"productId\":{b},\"quantity\":1.500}},{{\"productId\":{a},\"quantity\":1.0}}]}}", key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.True(second.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(1, await CountAsync(db => db.CreditSales.CountAsync(s => s.CustomerId == customerId)));
    }

    [Fact]
    public async Task Failed_request_does_not_consume_the_key()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        (int customerId, int productId) = await SetupAsync(creditLimit: 150m);
        string key = Guid.NewGuid().ToString();

        HttpResponseMessage overLimit = await PostAsync(shopkeeper, "/api/sales", Sale(customerId, productId, 2), key);
        Assert.Equal(HttpStatusCode.BadRequest, overLimit.StatusCode);
        await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 500 });
        HttpResponseMessage retried = await PostAsync(shopkeeper, "/api/sales", Sale(customerId, productId, 2), key);

        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.False(retried.Headers.Contains("Idempotent-Replayed"));
    }

    [Fact]
    public async Task Repeated_payment_with_the_same_key_is_recorded_and_allocated_once()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        (int customerId, int productId) = await SetupAsync();
        await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (productId, 3m)); // 300
        string key = Guid.NewGuid().ToString();
        object body = new { customerId, amount = 120, method = "UPI" };

        HttpResponseMessage first = await PostAsync(shopkeeper, "/api/payments", body, key);
        HttpResponseMessage second = await PostAsync(shopkeeper, "/api/payments", body, key);
        HttpResponseMessage third = await PostAsync(shopkeeper, "/api/payments", body, key);

        JsonElement original = await TestApi.ReadCreatedAsync(first);
        JsonElement replay = await TestApi.ReadCreatedAsync(third);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.True(third.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(original.GetProperty("paymentId").GetInt32(), replay.GetProperty("paymentId").GetInt32());
        Assert.Equal(180m, original.GetProperty("outstandingAfterPayment").GetDecimal());
        Assert.Equal(180m, replay.GetProperty("outstandingAfterPayment").GetDecimal());
        Assert.Equal(original.GetProperty("allocations").GetRawText(), replay.GetProperty("allocations").GetRawText());

        Assert.Equal(1, await CountAsync(db => db.Payments.CountAsync(p => p.CustomerId == customerId)));
        Assert.Equal(1, await CountAsync(db => db.PaymentAllocations.CountAsync(a => a.CustomerId == customerId)));
        Assert.Equal(180m, await OutstandingAsync(customerId));
        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task Same_payment_key_with_a_different_amount_is_a_conflict_and_changes_nothing()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        (int customerId, int productId) = await SetupAsync();
        await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (productId, 3m));
        string key = Guid.NewGuid().ToString();
        await TestApi.ReadCreatedAsync(await PostAsync(shopkeeper, "/api/payments", new { customerId, amount = 50, method = "CASH" }, key));

        HttpResponseMessage conflict = await PostAsync(shopkeeper, "/api/payments", new { customerId, amount = 60, method = "CASH" }, key);

        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(250m, await OutstandingAsync(customerId));
        Assert.Equal(1, await CountAsync(db => db.Payments.CountAsync(p => p.CustomerId == customerId)));
    }

    [Fact]
    public async Task Sale_and_payment_keys_are_independent()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        (int customerId, int productId) = await SetupAsync();
        string key = Guid.NewGuid().ToString();

        Assert.Equal(HttpStatusCode.Created, (await PostAsync(shopkeeper, "/api/sales", Sale(customerId, productId, 1), key)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(shopkeeper, "/api/payments", new { customerId, amount = 10, method = "CASH" }, key)).StatusCode);
        Assert.Equal(1, await CountAsync(db => db.CreditSales.CountAsync(s => s.CustomerId == customerId)));
        Assert.Equal(1, await CountAsync(db => db.Payments.CountAsync(p => p.CustomerId == customerId)));
    }

    [Fact]
    public async Task Sales_and_payments_without_a_key_are_rejected_and_nothing_is_recorded()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        (int customerId, int productId) = await SetupAsync();
        await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (productId, 1m)); // with a key: outstanding 100

        HttpResponseMessage saleWithoutKey = await TestApi.SendJsonAsync(staff, "/api/sales", Sale(customerId, productId, 1), null);
        HttpResponseMessage paymentWithoutKey = await TestApi.SendJsonAsync(shopkeeper, "/api/payments", new { customerId, amount = 10, method = "CASH" }, null);
        HttpResponseMessage saleWithEmptyKey = await TestApi.SendJsonAsync(staff, "/api/sales", Sale(customerId, productId, 1), string.Empty);

        Assert.Equal(HttpStatusCode.BadRequest, saleWithoutKey.StatusCode);
        Assert.Contains("Idempotency-Key", await saleWithoutKey.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, paymentWithoutKey.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, saleWithEmptyKey.StatusCode);
        Assert.Equal(1, await CountAsync(db => db.CreditSales.CountAsync(s => s.CustomerId == customerId)));
        Assert.Equal(0, await CountAsync(db => db.Payments.CountAsync(p => p.CustomerId == customerId)));
        Assert.Equal(100m, await OutstandingAsync(customerId));
    }

    [Fact]
    public async Task Every_stored_sale_and_payment_carries_a_key_and_fingerprint()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        (int customerId, int productId) = await SetupAsync();
        await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (productId, 2m));
        await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 50m));

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Assert.All(await db.CreditSales.Where(s => s.CustomerId == customerId).ToListAsync(), s =>
            Assert.True(s.IdempotencyKey.Length > 0 && s.IdempotencyRequestHash.Length == 64));
        Assert.All(await db.Payments.Where(p => p.CustomerId == customerId).ToListAsync(), p =>
            Assert.True(p.IdempotencyKey.Length > 0 && p.IdempotencyRequestHash.Length == 64));
    }

    [Theory]
    [InlineData("has spaces")]
    [InlineData("bad;key")]
    public async Task Invalid_keys_return_400(string key)
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        (int customerId, int productId) = await SetupAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(shopkeeper, "/api/sales", Sale(customerId, productId, 1), key)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(shopkeeper, "/api/sales", Sale(customerId, productId, 1), new string('k', 101))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(shopkeeper, "/api/payments", new { customerId, amount = 1, method = "CASH" }, key)).StatusCode);
        Assert.Equal(0, await CountAsync(db => db.CreditSales.CountAsync(s => s.CustomerId == customerId)));
    }

    [Fact]
    public async Task Staff_cannot_use_a_key_to_bypass_payment_authorization()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        (int customerId, int productId) = await SetupAsync();
        await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (productId, 1m));
        string key = Guid.NewGuid().ToString();
        object body = new { customerId, amount = 10, method = "CASH" };
        await TestApi.ReadCreatedAsync(await PostAsync(shopkeeper, "/api/payments", body, key));

        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(staff, "/api/payments", body, key)).StatusCode);
    }

    private async Task<(int CustomerId, int ProductId)> SetupAsync(decimal creditLimit = 1000m)
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        return (await TestApi.CreateCustomerAsync(shopkeeper, creditLimit), await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE"));
    }

    private static object Sale(int customerId, int productId, decimal quantity)
    {
        return new { customerId, items = new[] { new { productId, quantity } } };
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object body, string key)
    {
        return PostRawAsync(client, url, JsonSerializer.Serialize(body), key);
    }

    private static Task<HttpResponseMessage> PostRawAsync(HttpClient client, string url, string json, string key)
    {
        HttpRequestMessage request = new(HttpMethod.Post, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        request.Headers.Add("Idempotency-Key", key);
        return client.SendAsync(request);
    }

    private async Task<int> CountAsync(Func<ShopMateDbContext, Task<int>> query)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<ShopMateDbContext>());
    }

    private async Task<decimal> OutstandingAsync(int customerId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        return (await db.Customers.SingleAsync(c => c.Id == customerId)).OutstandingBalance;
    }
}
