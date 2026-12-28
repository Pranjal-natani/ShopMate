using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Data.Database;

using static ShopMate.Tests.Integration.FinancialApi;

namespace ShopMate.Tests.Integration;

/// <summary>A payment can never exceed the customer's current outstanding balance (not the credit limit).</summary>
public class PaymentValidationApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    [Theory]
    [InlineData("300", HttpStatusCode.Created)]
    [InlineData("500", HttpStatusCode.Created)]
    [InlineData("600", HttpStatusCode.BadRequest)]
    [InlineData("5000", HttpStatusCode.BadRequest)]
    [InlineData("500.01", HttpStatusCode.BadRequest)]
    [InlineData("0", HttpStatusCode.BadRequest)]
    [InlineData("-50", HttpStatusCode.BadRequest)]
    public async Task Payments_are_checked_against_the_outstanding_balance_of_500(string amount, HttpStatusCode expected)
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m); // the limit is far above the balance
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        await SaleAsync(shopkeeper, customerId, product, 5m); // outstanding 500.00
        decimal value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        HttpResponseMessage response = await TestApi.RecordPaymentAsync(shopkeeper, customerId, value);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.Created)
        {
            Assert.Equal(500m - value, await OutstandingAsync(shopkeeper, customerId));
        }
        else
        {
            JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(400, problem.GetProperty("status").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("detail").GetString()));
            Assert.Equal(500m, await OutstandingAsync(shopkeeper, customerId));
            await AssertNoPaymentAsync(customerId);
        }

        await factory.AssertFinancialConsistencyAsync();
    }

    [Fact]
    public async Task A_customer_with_nothing_outstanding_cannot_pay()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);

        HttpResponseMessage response = await TestApi.RecordPaymentAsync(shopkeeper, customerId, 1m);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("no outstanding balance", await TestApi.DetailAsync(response), StringComparison.Ordinal);
        await AssertNoPaymentAsync(customerId);
    }

    [Fact]
    public async Task After_a_reversal_the_limit_is_the_restored_outstanding_balance()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        await SaleAsync(shopkeeper, customerId, product, 5m);
        int paymentId = await PaymentAsync(shopkeeper, customerId, 500m);
        Assert.Equal(HttpStatusCode.BadRequest, (await TestApi.RecordPaymentAsync(shopkeeper, customerId, 1m)).StatusCode);

        await ReversePaymentOkAsync(shopkeeper, paymentId, "Customer paid 300, not 500");

        Assert.Equal(HttpStatusCode.BadRequest, (await TestApi.RecordPaymentAsync(shopkeeper, customerId, 500.01m)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await TestApi.RecordPaymentAsync(shopkeeper, customerId, 300m)).StatusCode);
        Assert.Equal(200m, await OutstandingAsync(shopkeeper, customerId));
        await factory.AssertFinancialConsistencyAsync();
    }

    private async Task AssertNoPaymentAsync(int customerId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Assert.False(await db.Payments.AnyAsync(p => p.CustomerId == customerId));
        Assert.False(await db.PaymentAllocations.AnyAsync(a => a.CustomerId == customerId));
        Assert.False(await db.Notifications.AnyAsync(n => n.CustomerId == customerId && n.PaymentId != null));
    }
}
