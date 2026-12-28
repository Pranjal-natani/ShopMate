using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Auth;
using ShopMate.Data.Database;
using ShopMate.Data.Identity;

namespace ShopMate.Tests.Integration;

/// <summary>
/// Own host (initialized shop, no Shopkeeper yet): the Admin creates the initial Shopkeeper and has system-level
/// access to exactly that account (BRD 2.1): suspend, restore and reset its password.
/// </summary>
public class AdminShopkeeperApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    private const string OwnerPassword = "Owner12345";
    private const string NewPassword = "Changed456Pw";

    [Fact]
    public async Task Admin_creates_the_initial_shopkeeper_once_and_manages_only_that_account()
    {
        TestUser adminUser = await AdminUserAsync();
        using HttpClient admin = factory.CreateClient(await factory.LoginAsync(adminUser.Email, adminUser.Password));
        string email = $"owner-{Guid.NewGuid():N}@shopmate.test";

        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/admin/shopkeeper/deactivate", null)).StatusCode); // none yet
        JsonElement created = await TestApi.ReadCreatedAsync(await admin.PostAsJsonAsync("/api/admin/shopkeeper",
            new { fullName = "Shop Owner", email, password = OwnerPassword }));
        int shopkeeperId = created.GetProperty("id").GetInt32();
        Assert.Equal("SHOPKEEPER", created.GetProperty("role").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/admin/shopkeeper",
            new { fullName = "Another", email = $"another-{Guid.NewGuid():N}@shopmate.test", password = OwnerPassword })).StatusCode);

        HttpResponseMessage login = await LoginAsync(email, OwnerPassword);
        Assert.Equal("SHOPKEEPER", (await TestApi.ReadOkAsync(login)).GetProperty("role").GetString());
        using HttpClient shopkeeper = factory.CreateClient(await factory.LoginAsync(email, OwnerPassword));

        // Staff and a customer exist before any recovery; recovery must not affect them.
        string staffEmail = $"staff-{Guid.NewGuid():N}@shopmate.test";
        Assert.Equal(HttpStatusCode.Created, (await shopkeeper.PostAsJsonAsync("/api/shop/staff", new { fullName = "Ravi", email = staffEmail, password = "Password123" })).StatusCode);
        (_, string customerEmail) = await TestApi.RegisterCustomerAsync(shopkeeper);
        using HttpClient customerClient = await TestApi.ActivateCustomerLoginAsync(factory, customerEmail);

        // Lockout after 5 wrong passwords, then the Admin resets the password (forgotten password).
        for (int i = 0; i < 5; i++)
        {
            await LoginAsync(email, "WrongPass123");
        }

        JsonElement locked = await TestApi.ReadOkAsync(await admin.GetAsync("/api/admin/shopkeeper"));
        Assert.True(locked.GetProperty("isLockedOut").GetBoolean());
        foreach (string field in new[] { "passwordHash", "securityStamp", "concurrencyStamp", "accessFailedCount" })
        {
            Assert.DoesNotContain(field, locked.GetRawText(), StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/shopkeeper/reset-password", new { newPassword = "weakpassword" })).StatusCode);
        HttpResponseMessage reset = await admin.PostAsJsonAsync("/api/admin/shopkeeper/reset-password", new { newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.False((await reset.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isLockedOut").GetBoolean());
        Assert.DoesNotContain(NewPassword, await reset.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, (await shopkeeper.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, OwnerPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);

        // Suspend and restore; old tokens stay revoked after reactivation.
        using HttpClient beforeSuspension = factory.CreateClient(await factory.LoginAsync(email, NewPassword));
        Assert.False((await TestApi.ReadOkAsync(await admin.PostAsync("/api/admin/shopkeeper/deactivate", null))).GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, NewPassword)).StatusCode);
        Assert.True((await TestApi.ReadOkAsync(await admin.PostAsync("/api/admin/shopkeeper/activate", null))).GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized, (await beforeSuspension.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);

        // Worst case: the Shopkeeper is both deactivated and locked out. The Admin recovers it without the Shopkeeper
        // logging in and without any normal shop operation: reset (clears the lockout), then activate.
        for (int i = 0; i < 5; i++)
        {
            await LoginAsync(email, "WrongPass123");
        }

        Assert.True((await TestApi.ReadOkAsync(await admin.GetAsync("/api/admin/shopkeeper"))).GetProperty("isLockedOut").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/admin/shopkeeper/deactivate", null)).StatusCode);

        const string RecoveredPassword = "Recovered789";
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/admin/shopkeeper/reset-password", new { newPassword = RecoveredPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, RecoveredPassword)).StatusCode); // still deactivated
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/admin/shopkeeper/activate", null)).StatusCode);
        JsonElement recovered = await TestApi.ReadOkAsync(await LoginAsync(email, RecoveredPassword));
        Assert.False(recovered.GetProperty("mustChangePassword").GetBoolean());
        using HttpClient recoveredShopkeeper = factory.CreateClient(recovered.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await recoveredShopkeeper.GetAsync("/api/customers")).StatusCode);

        // Staff and customers were never affected.
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(staffEmail, "Password123")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await customerClient.GetAsync("/api/customers/me")).StatusCode);

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        // The shop still points at the same, single Shopkeeper.
        Assert.Equal(shopkeeperId, (await db.Shops.SingleAsync()).ShopkeeperUserId);
        Assert.Equal(1, await db.UserRoles.CountAsync(ur => db.Roles.Any(r => r.Id == ur.RoleId && r.Name == UserRoles.Shopkeeper)));
        string id = shopkeeperId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (string action in new[] { "User.Created", "User.PasswordReset", "User.Deactivated", "User.Activated" })
        {
            var entry = await db.AuditLogs.Where(a => a.Action == action && a.EntityId == id).OrderBy(a => a.Id).FirstAsync();
            Assert.Equal(adminUser.Id, entry.UserId);
            Assert.DoesNotContain(NewPassword, entry.Details ?? string.Empty, StringComparison.Ordinal);
        }

        // The Admin's own account is never manageable and keeps working.
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(adminUser.Email, adminUser.Password)).StatusCode);
    }

    private async Task<TestUser> AdminUserAsync()
    {
        ApplicationUser admin = await factory.FindUserAsync(ShopMateApiFactory.AdminEmail);
        return new TestUser(admin.Id, ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword);
    }

    private async Task<HttpResponseMessage> LoginAsync(string email, string password)
    {
        using HttpClient client = factory.CreateClient();
        return await client.PostAsJsonAsync("/api/auth/login", new { email, password });
    }
}
