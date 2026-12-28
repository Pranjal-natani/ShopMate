using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using ShopMate.Business.Auth;

namespace ShopMate.Tests.Integration;

public class AuthorizationTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    private const string CreateShopkeeperUrl = "/api/admin/shopkeeper";
    private const string CreateStaffUrl = "/api/shop/staff";

    // Admin creating the initial Shopkeeper: ShopApiTests and AdminShopkeeperApiTests (one per shop).

    [Fact]
    public async Task Shopkeeper_creates_staff_and_the_staff_member_can_log_in()
    {
        TestUser shopkeeper = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        using HttpClient client = factory.CreateClient(await factory.LoginAsync(shopkeeper.Email, shopkeeper.Password));
        object staff = NewAccount();

        HttpResponseMessage response = await client.PostAsJsonAsync(CreateStaffUrl, staff);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("STAFF", body.GetProperty("role").GetString());
        string staffEmail = body.GetProperty("email").GetString()!;
        Assert.False(string.IsNullOrEmpty(await factory.LoginAsync(staffEmail, "Password123")));
    }

    [Fact]
    public async Task Multiple_staff_accounts_are_allowed()
    {
        TestUser shopkeeper = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        using HttpClient client = factory.CreateClient(await factory.LoginAsync(shopkeeper.Email, shopkeeper.Password));

        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(CreateStaffUrl, NewAccount())).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(CreateStaffUrl, NewAccount())).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Shopkeeper, CreateShopkeeperUrl)]
    [InlineData(UserRoles.Staff, CreateShopkeeperUrl)]
    [InlineData(UserRoles.Customer, CreateShopkeeperUrl)]
    [InlineData(UserRoles.Admin, CreateStaffUrl)]
    [InlineData(UserRoles.Staff, CreateStaffUrl)]
    [InlineData(UserRoles.Customer, CreateStaffUrl)]
    public async Task Roles_without_permission_get_403(string role, string url)
    {
        string token = role == UserRoles.Admin
            ? await AdminTokenAsync()
            : await LoginAsNewUserAsync(role);
        using HttpClient client = factory.CreateClient(token);

        HttpResponseMessage response = await client.PostAsJsonAsync(url, NewAccount());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(CreateShopkeeperUrl)]
    [InlineData(CreateStaffUrl)]
    public async Task Anonymous_callers_get_401(string url)
    {
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(url, NewAccount());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Token_role_claim_cannot_be_elevated_without_the_signing_key()
    {
        // A Staff user forges an Admin role claim but cannot sign it with the server's key.
        TestUser staff = await factory.CreateUserAsync(UserRoles.Staff);
        string forged = await factory.CreateCustomTokenAsync(
            staff.Email, UserRoles.Admin, signingKey: "attacker-chosen-signing-key-0123456789-abcdefgh");
        using HttpClient client = factory.CreateClient(forged);

        HttpResponseMessage response = await client.PostAsJsonAsync(CreateShopkeeperUrl, NewAccount());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Duplicate_email_is_rejected_with_400()
    {
        using HttpClient client = factory.CreateClient(await LoginAsNewUserAsync(UserRoles.Shopkeeper));
        object account = NewAccount();
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(CreateStaffUrl, account)).StatusCode);

        HttpResponseMessage duplicate = await client.PostAsJsonAsync(CreateStaffUrl, account);

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal(
            "An account with this email already exists.",
            (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("password123")] // no upper-case letter
    [InlineData("PASSWORD123")] // no lower-case letter
    [InlineData("Passwordxx")] // no digit
    [InlineData("Pass12")] // too short
    public async Task Weak_passwords_are_rejected_with_400(string password)
    {
        using HttpClient client = factory.CreateClient(await LoginAsNewUserAsync(UserRoles.Shopkeeper));

        HttpResponseMessage response = await client.PostAsJsonAsync(
            CreateStaffUrl, new { fullName = "Weak", email = $"weak-{Guid.NewGuid():N}@shopmate.test", password });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task There_is_no_endpoint_to_create_an_admin_or_register_publicly()
    {
        using HttpClient client = factory.CreateClient();

        foreach (string url in new[] { "/api/auth/register", "/api/admin", "/api/admin/admin", "/api/users" })
        {
            HttpResponseMessage response = await client.PostAsJsonAsync(url, NewAccount());
            Assert.True(
                response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.MethodNotAllowed,
                $"{url} returned {(int)response.StatusCode}");
        }
    }

    private Task<string> AdminTokenAsync()
    {
        return factory.LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword);
    }

    private async Task<string> LoginAsNewUserAsync(string role)
    {
        TestUser user = await factory.CreateUserAsync(role);
        return await factory.LoginAsync(user.Email, user.Password);
    }

    private static object NewAccount()
    {
        return new { fullName = "New User", email = $"new-{Guid.NewGuid():N}@shopmate.test", password = "Password123" };
    }
}
