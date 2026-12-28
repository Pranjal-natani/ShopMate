using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using ShopMate.Business.Auth;

namespace ShopMate.Tests.Integration;

public class ProductApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    [Fact]
    public async Task Shopkeeper_adds_the_brd_example_product_with_default_unit()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        string name = Unique("Rice 1kg");

        HttpResponseMessage response = await shopkeeper.PostAsJsonAsync("/api/products", new { name, sellingPrice = 65.00 });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(name, body.GetProperty("name").GetString());
        Assert.Equal(65.00m, body.GetProperty("sellingPrice").GetDecimal());
        Assert.Equal("PIECE", body.GetProperty("unit").GetString());
        Assert.True(body.GetProperty("isActive").GetBoolean());
    }

    [Theory]
    [InlineData("KG")]
    [InlineData("GRAM")]
    [InlineData("LITRE")]
    [InlineData("PIECE")]
    [InlineData("PACKET")]
    public async Task All_units_of_measurement_are_supported(string unit)
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);

        HttpResponseMessage response = await shopkeeper.PostAsJsonAsync("/api/products", new { name = Unique(unit), sellingPrice = 10, unit });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(unit, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("unit").GetString());
    }

    [Theory]
    [InlineData("{\"name\":\"P\",\"sellingPrice\":0}")]
    [InlineData("{\"name\":\"P\",\"sellingPrice\":-5}")]
    [InlineData("{\"name\":\"P\",\"sellingPrice\":10.999}")]
    [InlineData("{\"name\":\"P\"}")]
    [InlineData("{\"name\":\"P\",\"sellingPrice\":10,\"unit\":\"BOX\"}")]
    [InlineData("{\"name\":\"\",\"sellingPrice\":10}")]
    public async Task Invalid_products_return_400(string json)
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);

        HttpResponseMessage response = await shopkeeper.PostAsync(
            "/api/products", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Active_names_are_unique_but_a_deactivated_name_can_be_reused()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        string name = Unique("Sugar");
        int firstId = await CreateProduct(shopkeeper, name, 40);

        HttpResponseMessage duplicate = await shopkeeper.PostAsJsonAsync("/api/products", new { name, sellingPrice = 41 });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await shopkeeper.PostAsync($"/api/products/{firstId}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await shopkeeper.PostAsJsonAsync("/api/products", new { name, sellingPrice = 42 })).StatusCode);
    }

    [Fact]
    public async Task Staff_sees_only_active_products_and_a_deactivated_product_remains_readable()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        string prefix = Unique("Catalogue");
        int activeId = await CreateProduct(shopkeeper, prefix + " Active", 10);
        int inactiveId = await CreateProduct(shopkeeper, prefix + " Inactive", 10);
        await shopkeeper.PostAsync($"/api/products/{inactiveId}/deactivate", null);
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);

        JsonElement list = await staff.GetFromJsonAsync<JsonElement>($"/api/products?search={Uri.EscapeDataString(prefix)}");
        JsonElement deactivated = await staff.GetFromJsonAsync<JsonElement>($"/api/products/{inactiveId}");

        Assert.Equal(activeId, Assert.Single(list.EnumerateArray()).GetProperty("productId").GetInt32());
        Assert.False(deactivated.GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task Shopkeeper_updates_price_and_unit()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        string name = Unique("Oil");
        int productId = await CreateProduct(shopkeeper, name, 120);

        HttpResponseMessage response = await shopkeeper.PutAsJsonAsync($"/api/products/{productId}", new { name, sellingPrice = 125.50, unit = "LITRE" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(125.50m, body.GetProperty("sellingPrice").GetDecimal());
        Assert.Equal("LITRE", body.GetProperty("unit").GetString());
    }

    [Fact]
    public async Task Only_the_shopkeeper_manages_products_and_customers_cannot_read_the_catalogue()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        int productId = await CreateProduct(shopkeeper, Unique("Locked"), 10);
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        using HttpClient customer = await factory.CreateClientAsAsync(UserRoles.Customer);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync("/api/products", new { name = Unique("S"), sellingPrice = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PutAsJsonAsync($"/api/products/{productId}", new { name = "S", sellingPrice = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync($"/api/products/{productId}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/products")).StatusCode);
    }

    [Fact]
    public async Task Unknown_product_returns_404()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);

        Assert.Equal(HttpStatusCode.NotFound, (await shopkeeper.GetAsync("/api/products/987654")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await shopkeeper.PostAsync("/api/products/987654/deactivate", null)).StatusCode);
    }

    private static async Task<int> CreateProduct(HttpClient client, string name, decimal price)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/products", new { name, sellingPrice = price, unit = "KG" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("productId").GetInt32();
    }

    private static string Unique(string name)
    {
        return $"{name} {Guid.NewGuid().ToString("N")[..6]}";
    }
}
