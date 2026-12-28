using System.Net;
using System.Text.Json;

using ShopMate.Business.Auth;

namespace ShopMate.Tests.Integration.SqlServer;

/// <summary>Shared helpers for tests that run the real API against SQL Server (the temporary ShopMateDb_Test).</summary>
[Collection(SqlServerCollection.Name)]
public abstract class SqlServerTestBase(SqlServerFixture fixture) : IAsyncLifetime
{
    protected SqlServerFixture Db => fixture;

    protected SqlServerApiFactory Factory => fixture.Factory;

    public Task InitializeAsync()
    {
        Factory.Hooks.Reset();
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        Factory.Hooks.Reset();
        return Task.CompletedTask;
    }

    protected async Task<(HttpClient Client, TestUser User)> ShopkeeperAsync()
    {
        TestUser user = await Factory.CreateUserAsync(UserRoles.Shopkeeper);
        return (Factory.CreateClient(await Factory.LoginAsync(user.Email, user.Password)), user);
    }

    protected async Task<int> SaleAsync(HttpClient client, int customerId, params (int ProductId, decimal Quantity)[] items)
    {
        return (await TestApi.RecordSaleOkAsync(client, customerId, items)).GetProperty("saleId").GetInt32();
    }

    protected async Task<int> PaymentAsync(HttpClient client, int customerId, decimal amount, string method = "CASH")
    {
        return (await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(client, customerId, amount, method)))
            .GetProperty("paymentId").GetInt32();
    }

    protected Task<decimal> OutstandingAsync(int customerId)
    {
        return Db.ScalarAsync<decimal>($"SELECT OutstandingBalance FROM Customers WHERE Id = {customerId}");
    }

    /// <summary>Starts all requests at (nearly) the same moment and waits for every response.</summary>
    protected static async Task<HttpResponseMessage[]> InParallelAsync(int count, Func<int, Task<HttpResponseMessage>> send)
    {
        using Barrier barrier = new(count);
        Task<HttpResponseMessage>[] tasks = Enumerable.Range(0, count)
            .Select(i => Task.Run(() =>
            {
                barrier.SignalAndWait(TimeSpan.FromSeconds(30));
                return send(i);
            }))
            .ToArray();
        return await Task.WhenAll(tasks);
    }

    protected static string Codes(IEnumerable<HttpResponseMessage> responses)
    {
        return string.Join(" ", responses.GroupBy(r => (int)r.StatusCode).OrderBy(g => g.Key).Select(g => $"{g.Key}x{g.Count()}"));
    }

    protected static void AssertOnly(IEnumerable<HttpResponseMessage> responses, params HttpStatusCode[] allowed)
    {
        HttpResponseMessage[] all = responses.ToArray();
        Assert.True(all.All(r => allowed.Contains(r.StatusCode)), "Unexpected status codes: " + Codes(all));
    }

    protected static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }
}
