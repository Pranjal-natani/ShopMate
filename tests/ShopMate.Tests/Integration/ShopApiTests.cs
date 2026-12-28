using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Auth;
using ShopMate.Data.Database;

namespace ShopMate.Tests.Integration;

/// <summary>
/// Own host whose shop is not initialized: walks the BRD 4.1 setup sequence (initialize the shop, then the initial
/// Shopkeeper, then normal operations). The shop can be initialized only once per database.
/// </summary>
public class ShopApiTests(UninitializedShopApiFactory factory) : IClassFixture<UninitializedShopApiFactory>
{
    [Fact]
    public async Task Setup_runs_in_order_initialize_shop_then_initial_shopkeeper_then_operations()
    {
        using HttpClient admin = factory.CreateClient(await factory.LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword));
        // A Shopkeeper account that exists before initialization (for example written directly to the database)
        // still cannot operate the shop.
        using HttpClient earlyShopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        object owner = new { fullName = "Shop Owner", email = $"owner-{Guid.NewGuid():N}@shopmate.test", password = "Owner12345" };

        // Before initialization: no initial Shopkeeper, and every normal operation returns 409.
        HttpResponseMessage tooEarly = await admin.PostAsJsonAsync("/api/admin/shopkeeper", owner);
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);
        Assert.Contains("Initialize the shop", await TestApi.DetailAsync(tooEarly), StringComparison.Ordinal);
        HttpResponseMessage[] blocked =
        [
            await earlyShopkeeper.GetAsync("/api/customers"),
            await earlyShopkeeper.PostAsJsonAsync("/api/customers", new { name = "Early", phone = "9876543210", creditLimit = 100, email = TestApi.NewCustomerEmail(), password = "Customer123" }),
            await earlyShopkeeper.PostAsJsonAsync("/api/products", new { name = "Early", sellingPrice = 10 }),
            await earlyShopkeeper.PostAsJsonAsync("/api/shop/staff", new { fullName = "Early", email = $"early-{Guid.NewGuid():N}@shopmate.test", password = "Password123" }),
            await earlyShopkeeper.GetAsync("/api/reports/summary"),
            await TestApi.RecordPaymentAsync(earlyShopkeeper, 1, 10m),
            await staff.GetAsync("/api/products"),
            await TestApi.RecordSaleAsync(staff, 1, (1, 1m))
        ];
        Assert.All(blocked, r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Contains("has not been initialized", await TestApi.DetailAsync(blocked[0]), StringComparison.Ordinal);
        // Authentication and authorization still come first: no token gives 401 and a Staff member gets 403, not 409,
        // for a Shopkeeper-only API.
        using (HttpClient noToken = factory.CreateClient())
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await noToken.GetAsync("/api/customers")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await noToken.PostAsJsonAsync("/api/admin/shop", new { name = "X" })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/reports/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync("/api/admin/shop", new { name = "X" })).StatusCode);
        // Login, the caller's own account and reading the shop work before initialization.
        Assert.Equal(HttpStatusCode.OK, (await earlyShopkeeper.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync("/api/shop")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/admin/shopkeeper")).StatusCode);

        // Step 1: the Admin initializes the shop.
        HttpResponseMessage created = await admin.PostAsJsonAsync("/api/admin/shop",
            new { name = "Sharma General Store", address = "12 Market Road", phone = "98765 43210" });

        JsonElement shop = await TestApi.ReadCreatedAsync(created);
        Assert.Equal("Sharma General Store", shop.GetProperty("name").GetString());
        Assert.Equal("9876543210", shop.GetProperty("phone").GetString());
        Assert.Equal("Asia/Kolkata", shop.GetProperty("timeZone").GetString());
        Assert.Equal(TestApi.Date(TestClock.StartDate), shop.GetProperty("initializedOn").GetString());

        JsonElement read = await TestApi.ReadOkAsync(await staff.GetAsync("/api/shop"));
        Assert.Equal(shop.GetProperty("shopId").GetInt32(), read.GetProperty("shopId").GetInt32());

        HttpResponseMessage again = await admin.PostAsJsonAsync("/api/admin/shop", new { name = "Second Shop" });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("The shop has already been initialized.", await TestApi.DetailAsync(again));

        // Step 2: the Admin creates the initial Shopkeeper, exactly once.
        JsonElement shopkeeper = await TestApi.ReadCreatedAsync(await admin.PostAsJsonAsync("/api/admin/shopkeeper", owner));
        Assert.Equal("SHOPKEEPER", shopkeeper.GetProperty("role").GetString());
        Assert.DoesNotContain("Owner12345", shopkeeper.GetRawText(), StringComparison.Ordinal); // the password is never echoed
        Assert.False(shopkeeper.TryGetProperty("password", out _) || shopkeeper.TryGetProperty("passwordHash", out _));
        HttpResponseMessage second = await admin.PostAsJsonAsync("/api/admin/shopkeeper",
            new { fullName = "Second Owner", email = $"second-{Guid.NewGuid():N}@shopmate.test", password = "Owner12345" });
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("The initial Shopkeeper account has already been created.", await TestApi.DetailAsync(second));
        Assert.Equal(shopkeeper.GetProperty("id").GetInt32(),
            (await TestApi.ReadOkAsync(await admin.GetAsync("/api/admin/shopkeeper"))).GetProperty("id").GetInt32());

        // The Shopkeeper logs in; the token carries the SHOPKEEPER role.
        using HttpClient anonymous = factory.CreateClient();
        JsonElement login = await TestApi.ReadOkAsync(await anonymous.PostAsJsonAsync("/api/auth/login",
            new { email = shopkeeper.GetProperty("email").GetString(), password = "Owner12345" }));
        Assert.Equal(("SHOPKEEPER", "Bearer"), (login.GetProperty("role").GetString(), login.GetProperty("tokenType").GetString()));

        // Step 3: normal operations work.
        using HttpClient owned = factory.CreateClient(login.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await owned.GetAsync("/api/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await owned.PostAsJsonAsync("/api/shop/staff",
            new { fullName = "First Staff", email = $"staff-{Guid.NewGuid():N}@shopmate.test", password = "Password123" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/products")).StatusCode);

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Assert.Equal(1, await db.Shops.CountAsync());
        Assert.Equal(shopkeeper.GetProperty("id").GetInt32(), (await db.Shops.SingleAsync()).ShopkeeperUserId);
        Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.Action == "Shop.Initialized"));
        Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.Action == "Shop.InitialShopkeeperCreated"));
        Assert.False(await db.Users.AnyAsync(u => u.FullName == "Second Owner")); // the rejected second account was not kept
    }

    [Theory]
    [InlineData(UserRoles.Shopkeeper)]
    [InlineData(UserRoles.Staff)]
    [InlineData(UserRoles.Customer)]
    public async Task Only_the_admin_can_initialize_the_shop(string role)
    {
        using HttpClient client = await factory.CreateClientAsAsync(role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/admin/shop", new { name = "Not Allowed" })).StatusCode);
    }

    [Fact]
    public async Task Anonymous_callers_cannot_initialize_or_read_the_shop()
    {
        using HttpClient anonymous = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/admin/shop", new { name = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/shop")).StatusCode);

        // There is no public shop registration endpoint.
        HttpStatusCode publicRegistration = (await anonymous.PostAsJsonAsync("/api/shop", new { name = "X" })).StatusCode;
        Assert.True(publicRegistration is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.Unauthorized,
            $"POST /api/shop returned {(int)publicRegistration}");

        using IServiceScope scope = factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<ShopMateDbContext>().Shops.AnyAsync(s => s.Name == "X"));
    }

    [Theory]
    [InlineData("{\"name\":\"\"}")]
    [InlineData("{}")]
    [InlineData("{\"name\":\"Shop\",\"phone\":\"123\"}")]
    public async Task Invalid_shop_details_return_400(string json)
    {
        using HttpClient admin = factory.CreateClient(await factory.LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword));

        Assert.Equal(HttpStatusCode.BadRequest, (await TestApi.PostJsonAsync(admin, "/api/admin/shop", json)).StatusCode);
    }
}
