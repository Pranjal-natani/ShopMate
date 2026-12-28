using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using ShopMate.Business.Auth;

namespace ShopMate.Tests.Integration;

/// <summary>Small helpers for calling the API in integration tests.</summary>
internal static class TestApi
{
    public const string CustomerPassword = "Customer123";

    /// <summary>Registers a customer (every customer gets a login: a unique email and <see cref="CustomerPassword"/>).</summary>
    public static async Task<int> CreateCustomerAsync(HttpClient shopkeeper, decimal creditLimit = 5000m, string? name = null)
    {
        return (await RegisterCustomerAsync(shopkeeper, creditLimit, name)).CustomerId;
    }

    public static async Task<(int CustomerId, string Email)> RegisterCustomerAsync(
        HttpClient shopkeeper, decimal creditLimit = 5000m, string? name = null)
    {
        string email = NewCustomerEmail();
        HttpResponseMessage response = await shopkeeper.PostAsJsonAsync("/api/customers", new
        {
            name = name ?? "Customer " + Guid.NewGuid().ToString("N")[..6],
            phone = "9876543210",
            creditLimit,
            email,
            password = CustomerPassword
        });
        return ((await ReadCreatedAsync(response)).GetProperty("customerId").GetInt32(), email);
    }

    public static string NewCustomerEmail()
    {
        return $"customer-{Guid.NewGuid():N}@shopmate.test";
    }

    public static async Task<int> CreateProductAsync(HttpClient shopkeeper, decimal price, string unit = "KG", string? name = null)
    {
        HttpResponseMessage response = await shopkeeper.PostAsJsonAsync("/api/products", new
        {
            name = name ?? "Product " + Guid.NewGuid().ToString("N")[..8],
            sellingPrice = price,
            unit
        });
        return (await ReadCreatedAsync(response)).GetProperty("productId").GetInt32();
    }

    /// <summary>Registers a customer and returns its id plus a client authenticated as that customer.</summary>
    public static async Task<(int CustomerId, HttpClient Client)> CreateCustomerWithLoginAsync(
        ShopMateApiFactory factory, HttpClient shopkeeper, decimal creditLimit = 5000m)
    {
        (int customerId, string email) = await RegisterCustomerAsync(shopkeeper, creditLimit);
        return (customerId, await ActivateCustomerLoginAsync(factory, email));
    }

    /// <summary>Password the customer chooses at the first login (the initial one is <see cref="CustomerPassword"/>).</summary>
    public const string CustomerOwnPassword = "MyOwnPass789";

    /// <summary>
    /// First customer login: logs in with the initial password (which must be changed), changes it to
    /// <see cref="CustomerOwnPassword"/> and returns a client authenticated with a new token.
    /// </summary>
    public static async Task<HttpClient> ActivateCustomerLoginAsync(ShopMateApiFactory factory, string email)
    {
        using HttpClient anonymous = factory.CreateClient();
        JsonElement first = await ReadOkAsync(await anonymous.PostAsJsonAsync("/api/auth/login", new { email, password = CustomerPassword }));
        Assert.True(first.GetProperty("mustChangePassword").GetBoolean());

        using HttpClient initial = factory.CreateClient(first.GetProperty("accessToken").GetString());
        HttpResponseMessage changed = await initial.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = CustomerPassword, newPassword = CustomerOwnPassword });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);

        return factory.CreateClient(await factory.LoginAsync(email, CustomerOwnPassword));
    }

    /// <summary>Records a sale with a fresh Idempotency-Key (the header is mandatory).</summary>
    public static Task<HttpResponseMessage> RecordSaleAsync(HttpClient client, int customerId, params (int ProductId, decimal Quantity)[] items)
    {
        return SendJsonAsync(client, "/api/sales", new
        {
            customerId,
            items = items.Select(i => new { productId = i.ProductId, quantity = i.Quantity }).ToArray()
        }, NewKey());
    }

    /// <summary>POSTs <paramref name="body"/> as JSON with the given Idempotency-Key (no header when null).</summary>
    public static Task<HttpResponseMessage> SendJsonAsync(HttpClient client, string url, object body, string? idempotencyKey)
    {
        return SendRawAsync(client, url, JsonSerializer.Serialize(body), idempotencyKey);
    }

    public static Task<HttpResponseMessage> SendRawAsync(HttpClient client, string url, string json, string? idempotencyKey)
    {
        HttpRequestMessage request = new(HttpMethod.Post, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return client.SendAsync(request);
    }

    public static string NewKey()
    {
        return Guid.NewGuid().ToString();
    }

    public static async Task<JsonElement> RecordSaleOkAsync(HttpClient client, int customerId, params (int ProductId, decimal Quantity)[] items)
    {
        return await ReadCreatedAsync(await RecordSaleAsync(client, customerId, items));
    }

    public static Task<HttpResponseMessage> RecordPaymentAsync(
        HttpClient client, int customerId, decimal amount, string method = "CASH", string? paymentDate = null)
    {
        return SendJsonAsync(client, "/api/payments", new { customerId, amount, method, paymentDate }, NewKey());
    }

    /// <summary>
    /// POSTs raw JSON with a fresh Idempotency-Key, so that validation tests on /api/sales and /api/payments test
    /// the payload rather than a missing header (the header is ignored by other endpoints).
    /// </summary>
    public static Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string url, string json)
    {
        return SendRawAsync(client, url, json, NewKey());
    }

    public static async Task<JsonElement> ReadCreatedAsync(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"Expected 201 but got {(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement;
    }

    public static async Task<JsonElement> ReadOkAsync(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Expected 200 but got {(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement;
    }

    public static async Task<string> DetailAsync(HttpResponseMessage response)
    {
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString() ?? string.Empty;
    }

    public static string Date(DateOnly date)
    {
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public static Task<HttpClient> ShopkeeperAsync(ShopMateApiFactory factory)
    {
        return factory.CreateClientAsAsync(UserRoles.Shopkeeper);
    }
}
