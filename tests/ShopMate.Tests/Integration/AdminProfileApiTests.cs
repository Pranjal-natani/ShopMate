using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Auth;
using ShopMate.Data.Database;

namespace ShopMate.Tests.Integration;

/// <summary>The Admin edits the shop details and the Shopkeeper's name and login email.</summary>
public class AdminProfileApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    private const string OwnerPassword = "Owner12345";

    [Fact]
    public async Task Admin_changes_the_shop_details_but_not_its_time_zone_or_initialization_date()
    {
        using HttpClient admin = await AdminAsync();
        JsonElement before = await TestApi.ReadOkAsync(await admin.GetAsync("/api/shop"));

        JsonElement updated = await TestApi.ReadOkAsync(await admin.PutAsJsonAsync("/api/admin/shop",
            new { name = "  Sunrise Grocery  ", address = "4 Lake Road", phone = "+91 98765-43210" }));

        Assert.Equal("Sunrise Grocery", updated.GetProperty("name").GetString());
        Assert.Equal("4 Lake Road", updated.GetProperty("address").GetString());
        Assert.Equal("+919876543210", updated.GetProperty("phone").GetString());
        Assert.Equal(before.GetProperty("timeZone").GetString(), updated.GetProperty("timeZone").GetString());
        Assert.Equal(before.GetProperty("initializedOn").GetString(), updated.GetProperty("initializedOn").GetString());
        Assert.Equal("Sunrise Grocery", (await TestApi.ReadOkAsync(await admin.GetAsync("/api/shop"))).GetProperty("name").GetString());

        JsonElement cleared = await TestApi.ReadOkAsync(await admin.PutAsJsonAsync("/api/admin/shop", new { name = "Sunrise Grocery" }));
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("address").ValueKind);
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("phone").ValueKind);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/admin/shop", new { name = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/admin/shop", new { name = "X", phone = "12345" })).StatusCode);
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        Assert.Equal(HttpStatusCode.Forbidden, (await shopkeeper.PutAsJsonAsync("/api/admin/shop", new { name = "Mine" })).StatusCode);

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "Shop.Updated"));
    }

    [Fact]
    public async Task Admin_changes_the_shopkeepers_name_and_login_email()
    {
        using HttpClient admin = await AdminAsync();
        string oldEmail = $"owner-{Guid.NewGuid():N}@shopmate.test";
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync("/api/admin/shopkeeper",
            new { fullName = "Nobody", email = $"nobody-{Guid.NewGuid():N}@shopmate.test" })).StatusCode);
        await TestApi.ReadCreatedAsync(await admin.PostAsJsonAsync("/api/admin/shopkeeper",
            new { fullName = "Shop Owner", email = oldEmail, password = OwnerPassword }));
        using HttpClient signedIn = factory.CreateClient(await factory.LoginAsync(oldEmail, OwnerPassword));
        TestUser other = await factory.CreateUserAsync(UserRoles.Staff);
        string newEmail = $"o'brien-{Guid.NewGuid():N}@shopmate.test";

        HttpResponseMessage duplicate = await admin.PutAsJsonAsync("/api/admin/shopkeeper", new { fullName = "Shop Owner", email = other.Email.ToUpperInvariant() });
        JsonElement updated = await TestApi.ReadOkAsync(await admin.PutAsJsonAsync("/api/admin/shopkeeper",
            new { fullName = "  Meera Shah ", email = newEmail }));

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal("An account with this email already exists.", await TestApi.DetailAsync(duplicate));
        Assert.Equal(("Meera Shah", newEmail), (updated.GetProperty("fullName").GetString(), updated.GetProperty("email").GetString()));
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(oldEmail)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(newEmail)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await signedIn.GetAsync("/api/auth/me")).StatusCode); // existing session stays valid
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/admin/shopkeeper", new { fullName = "Meera", email = "not-an-email" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.PutAsJsonAsync("/api/admin/shopkeeper", new { fullName = "Me", email = newEmail })).StatusCode);

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "User.ProfileUpdated"));
    }

    [Fact]
    public async Task Shopkeeper_changes_a_staff_members_name_and_login_email_but_not_other_accounts()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        TestUser staff = await factory.CreateUserAsync(UserRoles.Staff);
        TestUser customer = await factory.CreateUserAsync(UserRoles.Customer);
        string newEmail = $"ravi-{Guid.NewGuid():N}@shopmate.test";

        JsonElement updated = await TestApi.ReadOkAsync(await shopkeeper.PutAsJsonAsync($"/api/shop/staff/{staff.Id}",
            new { fullName = " Ravi Kumar ", email = newEmail }));

        Assert.Equal(("Ravi Kumar", newEmail), (updated.GetProperty("fullName").GetString(), updated.GetProperty("email").GetString()));
        using (HttpClient anonymous = factory.CreateClient())
        {
            Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsJsonAsync("/api/auth/login", new { email = newEmail, password = staff.Password })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await shopkeeper.PutAsJsonAsync($"/api/shop/staff/{staff.Id}",
            new { fullName = "Ravi", email = customer.Email })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await shopkeeper.PutAsJsonAsync($"/api/shop/staff/{customer.Id}",
            new { fullName = "Not staff", email = $"x-{Guid.NewGuid():N}@shopmate.test" })).StatusCode);
        using HttpClient otherStaff = await factory.CreateClientAsAsync(UserRoles.Staff);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherStaff.PutAsJsonAsync($"/api/shop/staff/{staff.Id}",
            new { fullName = "Me", email = newEmail })).StatusCode);
    }

    private async Task<HttpClient> AdminAsync()
    {
        return factory.CreateClient(await factory.LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword));
    }

    private async Task<HttpResponseMessage> LoginAsync(string email)
    {
        using HttpClient client = factory.CreateClient();
        return await client.PostAsJsonAsync("/api/auth/login", new { email, password = OwnerPassword });
    }
}
