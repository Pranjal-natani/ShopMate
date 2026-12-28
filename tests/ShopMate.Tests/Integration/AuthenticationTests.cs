using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Data.Database;
using ShopMate.Data.Identity;

namespace ShopMate.Tests.Integration;

public class AuthenticationTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    [Fact]
    public async Task Admin_from_bootstrap_configuration_can_log_in()
    {
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/auth/login", new { email = ShopMateApiFactory.AdminEmail, password = ShopMateApiFactory.AdminPassword });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Bearer", body.GetProperty("tokenType").GetString());
        Assert.Equal("ADMIN", body.GetProperty("role").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("accessToken").GetString()));
        Assert.True(body.GetProperty("expiresAt").GetDateTimeOffset() > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_return_the_same_401()
    {
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage wrongPassword = await client.PostAsJsonAsync(
            "/api/auth/login", new { email = ShopMateApiFactory.AdminEmail, password = "WrongPass123" });
        HttpResponseMessage unknownEmail = await client.PostAsJsonAsync(
            "/api/auth/login", new { email = "nobody@shopmate.test", password = "WrongPass123" });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal("application/problem+json", wrongPassword.Content.Headers.ContentType?.MediaType);
        string detail1 = (await wrongPassword.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()!;
        string detail2 = (await unknownEmail.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()!;
        Assert.Equal("Invalid email or password.", detail1);
        Assert.Equal(detail1, detail2);
    }

    [Theory]
    [InlineData("", "Password123")]
    [InlineData("not-an-email", "Password123")]
    [InlineData("user@shopmate.test", "")]
    public async Task Invalid_login_request_returns_400(string email, string password)
    {
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Inactive_user_cannot_log_in()
    {
        TestUser user = await factory.CreateUserAsync(UserRoles.Staff, isActive: false);
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/auth/login", new { email = user.Email, password = user.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Account_is_locked_after_five_failed_attempts()
    {
        TestUser user = await factory.CreateUserAsync(UserRoles.Staff);
        using HttpClient client = factory.CreateClient();

        for (int attempt = 0; attempt < 5; attempt++)
        {
            await client.PostAsJsonAsync("/api/auth/login", new { email = user.Email, password = "WrongPass123" });
        }

        HttpResponseMessage correctPassword = await client.PostAsJsonAsync(
            "/api/auth/login", new { email = user.Email, password = user.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, correctPassword.StatusCode);
    }

    [Fact]
    public async Task Protected_endpoint_without_token_returns_401()
    {
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_returns_the_account_without_sensitive_identity_fields()
    {
        TestUser user = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        string token = await factory.LoginAsync(user.Email, user.Password);
        using HttpClient client = factory.CreateClient(token);

        HttpResponseMessage response = await client.GetAsync("/api/auth/me");
        string json = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = JsonDocument.Parse(json).RootElement;
        Assert.Equal(user.Id, body.GetProperty("id").GetInt32());
        Assert.Equal("SHOPKEEPER", body.GetProperty("role").GetString());
        // Field names as JSON keys ("mustChangePassword" is an intended, non-sensitive flag).
        foreach (string forbidden in new[] { "password", "passwordHash", "securityStamp", "concurrencyStamp", "accessFailedCount", "lockoutEnd" })
        {
            Assert.DoesNotContain($"\"{forbidden}\"", json, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(user.Password, json, StringComparison.Ordinal);
        Assert.False(body.GetProperty("mustChangePassword").GetBoolean());
    }

    [Fact]
    public async Task Access_token_does_not_contain_the_raw_security_stamp()
    {
        TestUser user = await factory.CreateUserAsync(UserRoles.Staff);
        string token = await factory.LoginAsync(user.Email, user.Password);
        ApplicationUser stored = await factory.FindUserAsync(user.Email);

        JsonWebToken jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);

        Assert.Equal(user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), jwt.Subject);
        Assert.Equal(UserRoles.Staff, jwt.GetClaim("role").Value);
        Assert.Equal("HS256", jwt.Alg);
        Assert.DoesNotContain(stored.SecurityStamp!, token, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tokens_with_wrong_key_issuer_audience_or_expired_lifetime_are_rejected()
    {
        TestUser user = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        string valid = await factory.CreateCustomTokenAsync(user.Email, UserRoles.Shopkeeper);
        string[] invalid =
        [
            await factory.CreateCustomTokenAsync(user.Email, UserRoles.Shopkeeper, signingKey: "another-signing-key-of-sufficient-length-0123456789"),
            await factory.CreateCustomTokenAsync(user.Email, UserRoles.Shopkeeper, issuer: "SomeoneElse"),
            await factory.CreateCustomTokenAsync(user.Email, UserRoles.Shopkeeper, audience: "AnotherApi"),
            await factory.CreateCustomTokenAsync(user.Email, UserRoles.Shopkeeper, issuedAt: DateTime.UtcNow.AddHours(-2), lifetime: TimeSpan.FromMinutes(60)),
            valid[..^4] + "AAAA", // tampered signature
            "not-a-jwt"
        ];

        using (HttpClient validClient = factory.CreateClient(valid))
        {
            Assert.Equal(HttpStatusCode.OK, (await validClient.GetAsync("/api/auth/me")).StatusCode);
        }

        foreach (string token in invalid)
        {
            using HttpClient client = factory.CreateClient(token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        }
    }

    [Fact]
    public async Task Signed_tokens_without_a_known_role_are_rejected_with_401_not_500()
    {
        TestUser user = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        string withoutRole = await factory.CreateCustomTokenAsync(user.Email, role: null);
        string unknownRole = await factory.CreateCustomTokenAsync(user.Email, role: "SuperUser");

        foreach (string token in new[] { withoutRole, unknownRole })
        {
            using HttpClient client = factory.CreateClient(token);
            // /api/auth/me is open to any authenticated user, so only the claim check can reject it.
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        }
    }

    [Fact]
    public async Task Unsigned_token_is_rejected()
    {
        TestUser user = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        ApplicationUser stored = await factory.FindUserAsync(user.Email);
        string unsigned = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = ShopMateApiFactory.Issuer,
            Audience = ShopMateApiFactory.Audience,
            Expires = DateTime.UtcNow.AddMinutes(30),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = stored.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["role"] = UserRoles.Admin,
                ["sstamp"] = ShopMate.Data.Security.JwtTokenService.HashSecurityStamp(stored.SecurityStamp)
            }
        });
        using HttpClient client = factory.CreateClient(unsigned);

        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/admin/shopkeeper", new { fullName = "X", email = "x@shopmate.test", password = "Password123" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_existing_tokens_and_a_new_login_works()
    {
        TestUser user = await factory.CreateUserAsync(UserRoles.Staff);
        string token = await factory.LoginAsync(user.Email, user.Password);
        using HttpClient client = factory.CreateClient(token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);

        HttpResponseMessage logout = await client.PostAsync("/api/auth/logout", content: null);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);

        string newToken = await factory.LoginAsync(user.Email, user.Password);
        using HttpClient newClient = factory.CreateClient(newToken);
        Assert.Equal(HttpStatusCode.OK, (await newClient.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Deactivating_a_user_rejects_tokens_issued_before()
    {
        TestUser user = await factory.CreateUserAsync(UserRoles.Staff);
        string token = await factory.LoginAsync(user.Email, user.Password);
        using HttpClient client = factory.CreateClient(token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);

        await factory.SetActiveAsync(user.Id, isActive: false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Blocked_customer_can_still_log_in_and_access_their_account()
    {
        // Customer.Status (purchasing) is independent of ApplicationUser.IsActive (login).
        TestUser user = await factory.CreateUserAsync(UserRoles.Customer);
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
            db.Customers.Add(new Customer
            {
                Name = "Blocked Customer",
                Phone = "9800000000",
                CreditLimit = 1000m,
                Status = CustomerStatus.Blocked,
                UserId = user.Id,
                CreatedAt = DateTime.UtcNow,
                CreatedByUserId = user.Id
            });
            await db.SaveChangesAsync();
        }

        string token = await factory.LoginAsync(user.Email, user.Password);
        using HttpClient client = factory.CreateClient(token);

        HttpResponseMessage me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal("CUSTOMER", (await me.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("role").GetString());
    }

    [Fact]
    public async Task Passwords_are_stored_only_as_hashes()
    {
        using HttpClient client = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        string email = $"hash-{Guid.NewGuid():N}@shopmate.test";
        const string password = "PlainText123";

        HttpResponseMessage created = await client.PostAsJsonAsync(
            "/api/shop/staff", new { fullName = "Hash Check", email, password });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        ApplicationUser stored = await factory.FindUserAsync(email);
        Assert.False(string.IsNullOrEmpty(stored.PasswordHash));
        Assert.DoesNotContain(password, stored.PasswordHash, StringComparison.Ordinal);
        using IServiceScope scope = factory.Services.CreateScope();
        IPasswordHasher<ApplicationUser> hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<ApplicationUser>>();
        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(stored, stored.PasswordHash!, password));
    }

    [Fact]
    public async Task Startup_initialization_is_idempotent_and_creates_four_roles_and_one_admin()
    {
        await factory.Services.InitializeIdentityAsync();
        await factory.Services.InitializeIdentityAsync();

        using IServiceScope scope = factory.Services.CreateScope();
        RoleManager<IdentityRole<int>> roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();
        UserManager<ApplicationUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        Assert.Equal(UserRoles.All.OrderBy(r => r), roleManager.Roles.Select(r => r.Name!).OrderBy(r => r).ToList());
        Assert.Single(await userManager.GetUsersInRoleAsync(UserRoles.Admin));
    }

    [Theory]
    [InlineData(UserRoles.Shopkeeper, "SHOPKEEPER")]
    [InlineData(UserRoles.Staff, "STAFF")]
    [InlineData(UserRoles.Customer, "CUSTOMER")]
    public async Task Login_returns_a_bearer_token_with_the_user_role(string role, string expected)
    {
        TestUser user = await factory.CreateUserAsync(role);
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/auth/login", new { email = user.Email, password = user.Password });

        JsonElement body = await TestApi.ReadOkAsync(response);
        Assert.Equal((expected, "Bearer"), (body.GetProperty("role").GetString(), body.GetProperty("tokenType").GetString()));
        using HttpClient authenticated = factory.CreateClient(body.GetProperty("accessToken").GetString());
        Assert.Equal(expected, (await TestApi.ReadOkAsync(await authenticated.GetAsync("/api/auth/me"))).GetProperty("role").GetString());
    }

    [Fact]
    public async Task Health_endpoint_is_anonymous()
    {
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
