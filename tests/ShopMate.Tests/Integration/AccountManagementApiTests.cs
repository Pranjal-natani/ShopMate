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
/// BRD 2.1/2.2 account boundaries: the Shopkeeper creates and manages Staff and resets customer logins; Staff and
/// Customers manage nothing. (The Admin's single Shopkeeper account is covered by <see cref="AdminShopkeeperApiTests"/>.)
/// </summary>
public class AccountManagementApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    private const string NewPassword = "Changed456Pw";

    [Fact]
    public async Task Deactivation_blocks_login_and_existing_tokens_and_reactivation_does_not_revive_old_tokens()
    {
        TestUser shopkeeperUser = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        using HttpClient shopkeeper = await ClientAsync(shopkeeperUser);
        TestUser staff = await factory.CreateUserAsync(UserRoles.Staff);
        string oldToken = await factory.LoginAsync(staff.Email, staff.Password);
        using HttpClient staffClient = factory.CreateClient(oldToken);
        Assert.Equal(HttpStatusCode.OK, (await staffClient.GetAsync("/api/auth/me")).StatusCode);

        JsonElement deactivated = await TestApi.ReadOkAsync(await shopkeeper.PostAsync($"/api/shop/staff/{staff.Id}/deactivate", null));

        Assert.False(deactivated.GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized, (await staffClient.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(staff.Email, staff.Password)).StatusCode);

        JsonElement reactivated = await TestApi.ReadOkAsync(await shopkeeper.PostAsync($"/api/shop/staff/{staff.Id}/activate", null));

        Assert.True(reactivated.GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized, (await staffClient.GetAsync("/api/auth/me")).StatusCode); // old token stays revoked
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(staff.Email, staff.Password)).StatusCode);
        Assert.Equal((shopkeeperUser.Id, shopkeeperUser.Id), (await AuditActorAsync("User.Deactivated", staff.Id), await AuditActorAsync("User.Activated", staff.Id)));
    }

    [Fact]
    public async Task Repeated_deactivation_is_idempotent_and_audited_once()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        TestUser staff = await factory.CreateUserAsync(UserRoles.Staff);

        Assert.Equal(HttpStatusCode.OK, (await shopkeeper.PostAsync($"/api/shop/staff/{staff.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await shopkeeper.PostAsync($"/api/shop/staff/{staff.Id}/deactivate", null)).StatusCode);

        Assert.Equal(1, await AuditCountAsync("User.Deactivated", staff.Id));
    }

    [Fact]
    public async Task Weak_reset_password_is_rejected_and_the_old_password_keeps_working()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        TestUser staff = await factory.CreateUserAsync(UserRoles.Staff);

        HttpResponseMessage reset = await shopkeeper.PostAsJsonAsync($"/api/shop/staff/{staff.Id}/reset-password", new { newPassword = "alllowercase1" });

        Assert.Equal(HttpStatusCode.BadRequest, reset.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(staff.Email, staff.Password)).StatusCode);
    }

    [Fact]
    public async Task Admin_has_no_routine_staff_or_customer_account_management()
    {
        using HttpClient admin = await AdminAsync();
        TestUser staff = await factory.CreateUserAsync(UserRoles.Staff);
        TestUser customer = await factory.CreateUserAsync(UserRoles.Customer);

        // The former Admin user-management routes no longer exist.
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/admin/users/{staff.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/admin/users/{customer.Id}/reset-password", new { newPassword = NewPassword })).StatusCode);
        // Staff management is the Shopkeeper's.
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/shop/staff")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync($"/api/shop/staff/{staff.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync("/api/shop/staff", new { fullName = "X", email = $"x-{Guid.NewGuid():N}@shopmate.test", password = "Password123" })).StatusCode);
        // Customer management, including customer logins, is the Shopkeeper's.
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync("/api/customers/1/reset-password", new { newPassword = NewPassword })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(staff.Email, staff.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(customer.Email, customer.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword)).StatusCode);
    }

    [Fact]
    public async Task Shopkeeper_manages_staff_only()
    {
        TestUser shopkeeperUser = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        using HttpClient shopkeeper = await ClientAsync(shopkeeperUser);
        TestUser staff = await factory.CreateUserAsync(UserRoles.Staff);
        TestUser otherShopkeeper = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        TestUser customer = await factory.CreateUserAsync(UserRoles.Customer);

        JsonElement list = await TestApi.ReadOkAsync(await shopkeeper.GetAsync("/api/shop/staff"));
        Assert.Contains(list.EnumerateArray(), a => a.GetProperty("id").GetInt32() == staff.Id);
        Assert.All(list.EnumerateArray(), a => Assert.Equal("STAFF", a.GetProperty("role").GetString()));
        Assert.Equal(HttpStatusCode.OK, (await shopkeeper.GetAsync($"/api/shop/staff/{staff.Id}")).StatusCode);
        foreach (string field in new[] { "passwordHash", "securityStamp", "concurrencyStamp", "accessFailedCount" })
        {
            Assert.DoesNotContain(field, list.GetRawText(), StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(HttpStatusCode.OK, (await shopkeeper.PostAsync($"/api/shop/staff/{staff.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(staff.Email, staff.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await shopkeeper.PostAsync($"/api/shop/staff/{staff.Id}/activate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await shopkeeper.PostAsJsonAsync($"/api/shop/staff/{staff.Id}/reset-password", new { newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(staff.Email, NewPassword)).StatusCode);
        Assert.Equal(shopkeeperUser.Id, await AuditActorAsync("User.PasswordReset", staff.Id));

        foreach (int outOfScope in new[] { otherShopkeeper.Id, customer.Id, shopkeeperUser.Id, (await AdminUserAsync()).Id })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await shopkeeper.GetAsync($"/api/shop/staff/{outOfScope}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await shopkeeper.PostAsync($"/api/shop/staff/{outOfScope}/deactivate", null)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await shopkeeper.PostAsJsonAsync($"/api/shop/staff/{outOfScope}/reset-password", new { newPassword = NewPassword })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(customer.Email, customer.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await shopkeeper.GetAsync("/api/admin/shopkeeper")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await shopkeeper.PostAsync("/api/admin/shopkeeper/deactivate", null)).StatusCode);
    }

    [Fact]
    public async Task Shopkeeper_resets_a_customer_login_password_and_revokes_its_tokens()
    {
        TestUser shopkeeperUser = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        using HttpClient shopkeeper = await ClientAsync(shopkeeperUser);
        (int customerId, string email) = await TestApi.RegisterCustomerAsync(shopkeeper);
        using HttpClient customer = await TestApi.ActivateCustomerLoginAsync(factory, email);
        int customerUserId = (await TestApi.ReadOkAsync(await customer.GetAsync("/api/auth/me"))).GetProperty("id").GetInt32();
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync($"/api/customers/{customerId}/reset-password", new { newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PostAsJsonAsync($"/api/customers/{customerId}/reset-password", new { newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await shopkeeper.PostAsJsonAsync($"/api/customers/{customerId}/reset-password", new { newPassword = "weakpassword" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await shopkeeper.PostAsJsonAsync("/api/customers/987654/reset-password", new { newPassword = NewPassword })).StatusCode);

        HttpResponseMessage reset = await shopkeeper.PostAsJsonAsync($"/api/customers/{customerId}/reset-password", new { newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(string.Empty, await reset.Content.ReadAsStringAsync()); // the password is never echoed
        Assert.Equal(HttpStatusCode.Unauthorized, (await customer.GetAsync($"/api/customers/{customerId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, TestApi.CustomerOwnPassword)).StatusCode);
        HttpResponseMessage afterReset = await LoginAsync(email, NewPassword);
        Assert.Equal(HttpStatusCode.OK, afterReset.StatusCode);
        // The Shopkeeper knows the new password, so the customer must choose a new one again.
        Assert.True((await afterReset.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(shopkeeperUser.Id, await AuditActorAsync("User.PasswordReset", customerUserId));
        Assert.Equal("ACTIVE", (await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/customers/{customerId}"))).GetProperty("status").GetString());
    }

    [Theory]
    [InlineData(UserRoles.Staff)]
    [InlineData(UserRoles.Customer)]
    public async Task Staff_and_customers_cannot_use_account_management(string role)
    {
        using HttpClient client = await factory.CreateClientAsAsync(role);
        TestUser target = await factory.CreateUserAsync(UserRoles.Staff);

        string[] gets = ["/api/admin/shopkeeper", "/api/shop/staff", $"/api/shop/staff/{target.Id}"];
        string[] posts = ["/api/admin/shopkeeper/deactivate", "/api/admin/shopkeeper/activate", $"/api/shop/staff/{target.Id}/deactivate", $"/api/shop/staff/{target.Id}/activate"];
        string[] resets = ["/api/admin/shopkeeper/reset-password", $"/api/shop/staff/{target.Id}/reset-password", "/api/customers/1/reset-password"];

        foreach (string url in gets)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        }

        foreach (string url in posts)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(url, null)).StatusCode);
        }

        foreach (string url in resets)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(url, new { newPassword = NewPassword })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(target.Email, target.Password)).StatusCode);
    }

    [Fact]
    public async Task Anonymous_callers_get_401_on_account_management()
    {
        using HttpClient anonymous = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/admin/shopkeeper")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/shop/staff")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/admin/shopkeeper/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/customers/1/reset-password", new { newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "x", newPassword = NewPassword })).StatusCode);
    }

    [Fact]
    public async Task No_operation_changes_a_role_even_when_a_role_is_sent()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        TestUser staff = await factory.CreateUserAsync(UserRoles.Staff);

        HttpResponseMessage reset = await TestApi.PostJsonAsync(shopkeeper, $"/api/shop/staff/{staff.Id}/reset-password",
            $"{{\"newPassword\":\"{NewPassword}\",\"role\":\"ADMIN\"}}");

        Assert.Equal("STAFF", (await reset.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("role").GetString());
        string token = await factory.LoginAsync(staff.Email, NewPassword);
        using HttpClient staffClient = factory.CreateClient(token);
        Assert.Equal("STAFF", (await TestApi.ReadOkAsync(await staffClient.GetAsync("/api/auth/me"))).GetProperty("role").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.GetAsync("/api/shop/staff")).StatusCode);
    }

    [Fact]
    public async Task User_changes_own_password_and_all_old_tokens_and_the_old_password_stop_working()
    {
        TestUser staff = await factory.CreateUserAsync(UserRoles.Staff);
        string token = await factory.LoginAsync(staff.Email, staff.Password);
        using HttpClient client = factory.CreateClient(token);

        HttpResponseMessage wrong = await client.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "WrongPass123", newPassword = NewPassword });
        HttpResponseMessage weak = await client.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = staff.Password, newPassword = "short1A" });
        HttpResponseMessage changed = await client.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = staff.Password, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Contains("current password is incorrect", await TestApi.DetailAsync(wrong), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(staff.Email, staff.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(staff.Email, NewPassword)).StatusCode);
        Assert.Equal(staff.Id, await AuditActorAsync("User.PasswordChanged", staff.Id));
    }

    [Fact]
    public async Task Customer_must_replace_the_initial_password_before_using_the_account()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        (int customerId, string email) = await TestApi.RegisterCustomerAsync(shopkeeper);

        // First login with the password the Shopkeeper set: the response tells the client to change it.
        HttpResponseMessage firstLogin = await LoginAsync(email, TestApi.CustomerPassword);
        JsonElement login = await TestApi.ReadOkAsync(firstLogin);
        Assert.Equal(("CUSTOMER", true), (login.GetProperty("role").GetString(), login.GetProperty("mustChangePassword").GetBoolean()));
        using HttpClient initial = factory.CreateClient(login.GetProperty("accessToken").GetString());

        // Only /api/auth works; every normal customer API answers 403 PASSWORD_CHANGE_REQUIRED.
        JsonElement me = await TestApi.ReadOkAsync(await initial.GetAsync("/api/auth/me"));
        Assert.True(me.GetProperty("mustChangePassword").GetBoolean());
        foreach (string url in new[] { "/api/customers/me", $"/api/customers/{customerId}", $"/api/customers/{customerId}/ledger", $"/api/customers/{customerId}/dues", "/api/notifications" })
        {
            HttpResponseMessage blocked = await initial.GetAsync(url);
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
            Assert.Equal("application/problem+json", blocked.Content.Headers.ContentType?.MediaType);
            Assert.Equal("PASSWORD_CHANGE_REQUIRED", (await blocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }

        // A wrong current password or a weak new one changes nothing.
        Assert.Equal(HttpStatusCode.BadRequest, (await initial.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "WrongPass123", newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await initial.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = TestApi.CustomerPassword, newPassword = "weak" })).StatusCode);
        Assert.True((await TestApi.ReadOkAsync(await initial.GetAsync("/api/auth/me"))).GetProperty("mustChangePassword").GetBoolean());

        // The change is for the caller's own account only (the endpoint takes no user id) and revokes the old token.
        HttpResponseMessage changed = await initial.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = TestApi.CustomerPassword, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await initial.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, TestApi.CustomerPassword)).StatusCode);

        // Logging in again with the new password: no change required, normal access, still read-only and own data only.
        JsonElement second = await TestApi.ReadOkAsync(await LoginAsync(email, NewPassword));
        Assert.False(second.GetProperty("mustChangePassword").GetBoolean());
        using HttpClient customer = factory.CreateClient(second.GetProperty("accessToken").GetString());
        Assert.Equal(customerId, (await TestApi.ReadOkAsync(await customer.GetAsync("/api/customers/me"))).GetProperty("customerId").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync($"/api/customers/{customerId}/ledger")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 1 })).StatusCode);

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        ApplicationUser stored = await db.Users.AsNoTracking().SingleAsync(u => u.Email == email);
        Assert.False(stored.MustChangePassword);
        string details = (await db.AuditLogs.SingleAsync(a => a.Action == "User.PasswordChanged" && a.EntityId == stored.Id.ToString())).Details!;
        Assert.Contains("\"InitialPasswordReplaced\":true", details, StringComparison.Ordinal);
        Assert.DoesNotContain(NewPassword, details, StringComparison.Ordinal);
        Assert.DoesNotContain(TestApi.CustomerPassword, details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Staff_and_shopkeeper_accounts_are_not_forced_to_change_their_password()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        string email = $"staff-{Guid.NewGuid():N}@shopmate.test";
        Assert.Equal(HttpStatusCode.Created, (await shopkeeper.PostAsJsonAsync("/api/shop/staff", new { fullName = "Ravi", email, password = "Password123" })).StatusCode);

        JsonElement login = await TestApi.ReadOkAsync(await LoginAsync(email, "Password123"));

        Assert.False(login.GetProperty("mustChangePassword").GetBoolean());
        using HttpClient staff = factory.CreateClient(login.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/products")).StatusCode);
    }

    [Fact]
    public async Task Wrong_current_passwords_count_towards_lockout()
    {
        TestUser staff = await factory.CreateUserAsync(UserRoles.Staff);
        using HttpClient client = factory.CreateClient(await factory.LoginAsync(staff.Email, staff.Password));

        for (int i = 0; i < 5; i++)
        {
            await client.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "WrongPass123", newPassword = NewPassword });
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(staff.Email, staff.Password)).StatusCode);
    }

    private async Task<HttpClient> AdminAsync()
    {
        return factory.CreateClient(await factory.LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword));
    }

    private async Task<HttpClient> ClientAsync(TestUser user)
    {
        return factory.CreateClient(await factory.LoginAsync(user.Email, user.Password));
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

    private async Task<int> AuditCountAsync(string action, int userId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        return await db.AuditLogs.CountAsync(a => a.Action == action && a.EntityId == userId.ToString());
    }

    private async Task<int?> AuditActorAsync(string action, int userId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        return (await db.AuditLogs.SingleAsync(a => a.Action == action && a.EntityId == userId.ToString())).UserId;
    }
}
