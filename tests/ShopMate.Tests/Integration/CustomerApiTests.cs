using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Data.Database;

namespace ShopMate.Tests.Integration;

public class CustomerApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    [Fact]
    public async Task Shopkeeper_registers_a_customer_with_the_brd_response_fields()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);

        string email = TestApi.NewCustomerEmail();

        HttpResponseMessage response = await shopkeeper.PostAsJsonAsync(
            "/api/customers", new { name = "Amit Sharma", phone = "98765 43210", creditLimit = 5000, email, password = "Welcome123" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        string raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Welcome123", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("password", raw, StringComparison.OrdinalIgnoreCase);
        JsonElement body = JsonDocument.Parse(raw).RootElement;
        Assert.True(body.GetProperty("customerId").GetInt32() > 0);
        Assert.Equal("Amit Sharma", body.GetProperty("name").GetString());
        Assert.Equal("9876543210", body.GetProperty("phone").GetString());
        Assert.Equal(5000m, body.GetProperty("creditLimit").GetDecimal());
        Assert.Equal(0m, body.GetProperty("outstanding").GetDecimal());
        Assert.Equal(5000m, body.GetProperty("availableCredit").GetDecimal());
        Assert.Equal("ACTIVE", body.GetProperty("status").GetString());
        Assert.True(body.GetProperty("hasLoginAccount").GetBoolean());

        // Every registered customer can log in with the credentials set at registration (BRD 2.4); the initial
        // password must be replaced first (see AccountManagementApiTests), after which the customer sees their account.
        using HttpClient anonymous = factory.CreateClient();
        Assert.True((await TestApi.ReadOkAsync(await anonymous.PostAsJsonAsync("/api/auth/login", new { email, password = "Welcome123" })))
            .GetProperty("mustChangePassword").GetBoolean());
        using HttpClient initial = factory.CreateClient(await factory.LoginAsync(email, "Welcome123"));
        Assert.Equal(HttpStatusCode.NoContent, (await initial.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = "Welcome123", newPassword = TestApi.CustomerOwnPassword })).StatusCode);
        using HttpClient customer = factory.CreateClient(await factory.LoginAsync(email, TestApi.CustomerOwnPassword));
        JsonElement me = await TestApi.ReadOkAsync(await customer.GetAsync("/api/customers/me"));
        Assert.Equal(body.GetProperty("customerId").GetInt32(), me.GetProperty("customerId").GetInt32());
        Assert.Equal("CUSTOMER", (await TestApi.ReadOkAsync(await customer.GetAsync("/api/auth/me"))).GetProperty("role").GetString());
    }

    [Fact]
    public async Task Rejected_login_details_leave_neither_a_customer_nor_an_account()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        string takenEmail = TestApi.NewCustomerEmail();
        string name = "Atomic " + Guid.NewGuid().ToString("N")[..8];
        Assert.Equal(HttpStatusCode.Created, (await shopkeeper.PostAsJsonAsync("/api/customers",
            new { name = "First", phone = "9876543210", creditLimit = 100, email = takenEmail, password = "Customer123" })).StatusCode);

        HttpResponseMessage duplicate = await shopkeeper.PostAsJsonAsync("/api/customers",
            new { name, phone = "9876543210", creditLimit = 100, email = takenEmail, password = "Customer123" });
        HttpResponseMessage weak = await shopkeeper.PostAsJsonAsync("/api/customers",
            new { name, phone = "9876543210", creditLimit = 100, email = TestApi.NewCustomerEmail(), password = "weakpassword" });

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal("An account with this email already exists.", await TestApi.DetailAsync(duplicate));
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Assert.False(await db.Customers.AnyAsync(c => c.Name == name));
        Assert.False(await db.Users.AnyAsync(u => u.FullName == name));
        // No customer without a login account.
        Assert.Equal(0, await db.Customers.CountAsync(c => !db.Users.Any(u => u.Id == c.UserId)));
    }

    [Fact]
    public async Task Shopkeeper_searches_customers_by_name_and_contact_number()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        string unique = Guid.NewGuid().ToString("N")[..8];
        int customerId = await ReadId(await CreateCustomer(shopkeeper, $"Shopkeeper Search {unique}", "9333311111"));

        JsonElement byName = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/customers?search={unique}"));
        JsonElement byPhone = await TestApi.ReadOkAsync(await shopkeeper.GetAsync("/api/customers?search=93333-111&pageSize=100"));

        JsonElement found = Assert.Single(byName.GetProperty("items").EnumerateArray());
        Assert.Equal((customerId, 5000m), (found.GetProperty("customerId").GetInt32(), found.GetProperty("availableCredit").GetDecimal()));
        Assert.Contains(byPhone.GetProperty("items").EnumerateArray(), c => c.GetProperty("customerId").GetInt32() == customerId);
        Assert.Equal((1, 50), (byName.GetProperty("page").GetInt32(), byName.GetProperty("pageSize").GetInt32()));
    }

    [Fact]
    public async Task Customers_may_share_a_phone_number()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);

        Assert.Equal(HttpStatusCode.Created, (await CreateCustomer(shopkeeper, "Family One", "9000000001")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await CreateCustomer(shopkeeper, "Family Two", "9000000001")).StatusCode);
    }

    [Theory]
    [InlineData("{\"name\":\"A\",\"phone\":\"9876543210\",\"email\":\"a-1@shopmate.test\",\"password\":\"Customer123\"}")] // credit limit missing
    [InlineData("{\"name\":\"A\",\"phone\":\"9876543210\",\"creditLimit\":-1,\"email\":\"a-2@shopmate.test\",\"password\":\"Customer123\"}")]
    [InlineData("{\"name\":\"A\",\"phone\":\"9876543210\",\"creditLimit\":100.555,\"email\":\"a-3@shopmate.test\",\"password\":\"Customer123\"}")]
    [InlineData("{\"name\":\"A\",\"phone\":\"12345\",\"creditLimit\":100,\"email\":\"a-4@shopmate.test\",\"password\":\"Customer123\"}")]
    [InlineData("{\"name\":\"\",\"phone\":\"9876543210\",\"creditLimit\":100,\"email\":\"a-5@shopmate.test\",\"password\":\"Customer123\"}")]
    [InlineData("{\"name\":\"A\",\"phone\":\"9876543210\",\"creditLimit\":100}")] // login credentials missing
    [InlineData("{\"name\":\"A\",\"phone\":\"9876543210\",\"creditLimit\":100,\"email\":\"not-an-email\",\"password\":\"Customer123\"}")]
    [InlineData("{\"name\":\"A\",\"phone\":\"9876543210\",\"creditLimit\":100,\"email\":\"a-6@shopmate.test\"}")]
    public async Task Invalid_customer_registration_returns_400(string json)
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);

        HttpResponseMessage response = await shopkeeper.PostAsync(
            "/api/customers", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Staff_and_customers_cannot_register_or_modify_customers()
    {
        int customerId = await CreateCustomerAsShopkeeper("Restricted", "9111111111");
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        using HttpClient customer = await factory.CreateClientAsAsync(UserRoles.Customer);

        foreach (HttpClient client in new[] { staff, customer })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await CreateCustomer(client, "X", "9876543210")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/customers/{customerId}", new { name = "X", phone = "9876543210" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 999999 })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/api/customers/{customerId}/status", new { status = "ACTIVE" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/customers/{customerId}/reset-password", new { newPassword = "Password123" })).StatusCode);
        }

        using HttpClient anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/customers")).StatusCode);
    }

    [Fact]
    public async Task Staff_can_search_by_name_or_phone_and_view_available_credit()
    {
        string unique = Guid.NewGuid().ToString("N")[..8];
        int customerId = await CreateCustomerAsShopkeeper($"Search {unique}", "9222233333");
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);

        JsonElement byName = await staff.GetFromJsonAsync<JsonElement>($"/api/customers?search={unique}");
        JsonElement byPhone = await staff.GetFromJsonAsync<JsonElement>("/api/customers?search=92222-33");
        JsonElement single = await staff.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}");

        Assert.Equal(customerId, Assert.Single(byName.GetProperty("items").EnumerateArray()).GetProperty("customerId").GetInt32());
        Assert.Equal(1, byName.GetProperty("totalCount").GetInt32());
        Assert.Contains(byPhone.GetProperty("items").EnumerateArray(), c => c.GetProperty("customerId").GetInt32() == customerId);
        Assert.Equal(5000m, single.GetProperty("availableCredit").GetDecimal());
    }

    [Fact]
    public async Task Search_is_paged_ordered_by_name_and_validates_paging()
    {
        string unique = Guid.NewGuid().ToString("N")[..8];
        List<int> ids = [];
        foreach (string suffix in new[] { "C", "A", "B" })
        {
            ids.Add(await CreateCustomerAsShopkeeper($"Paged {unique} {suffix}", "9444455555"));
        }

        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        JsonElement first = await staff.GetFromJsonAsync<JsonElement>($"/api/customers?search={unique}&page=1&pageSize=2");
        JsonElement second = await staff.GetFromJsonAsync<JsonElement>($"/api/customers?search={unique}&page=2&pageSize=2");

        Assert.Equal((3, 2, 2), (first.GetProperty("totalCount").GetInt32(), first.GetProperty("totalPages").GetInt32(), first.GetProperty("pageSize").GetInt32()));
        Assert.Equal(new[] { $"Paged {unique} A", $"Paged {unique} B" },
            first.GetProperty("items").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
        Assert.Equal($"Paged {unique} C", Assert.Single(second.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());

        foreach (string query in new[] { "page=0", "pageSize=0", "pageSize=101", "page=-1" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await staff.GetAsync($"/api/customers?{query}")).StatusCode);
        }
    }

    [Fact]
    public async Task Timestamps_are_returned_as_utc_with_a_z_suffix()
    {
        int customerId = await CreateCustomerAsShopkeeper("Utc Check", "9555566666");
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);

        // Read back from the database (not the object created in the same request).
        string json = await staff.GetStringAsync($"/api/customers/{customerId}");
        string createdAt = JsonDocument.Parse(json).RootElement.GetProperty("createdAt").GetString()!;

        Assert.EndsWith("Z", createdAt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Shopkeeper_updates_details_and_credit_limit_and_the_change_is_audited()
    {
        TestUser shopkeeperUser = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        using HttpClient shopkeeper = factory.CreateClient(await factory.LoginAsync(shopkeeperUser.Email, shopkeeperUser.Password));
        int customerId = await ReadId(await CreateCustomer(shopkeeper, "Before", "9333344444"));

        HttpResponseMessage updated = await shopkeeper.PutAsJsonAsync($"/api/customers/{customerId}", new { name = "After", phone = "9333355555" });
        HttpResponseMessage limit = await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 7500.50 });

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("After", (await updated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.OK, limit.StatusCode);
        Assert.Equal(7500.50m, (await limit.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("availableCredit").GetDecimal());

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        AuditLog audit = await db.AuditLogs.SingleAsync(a => a.Action == "Customer.CreditLimitChanged" && a.EntityId == customerId.ToString());
        Assert.Equal(shopkeeperUser.Id, audit.UserId);
        Assert.Contains("\"PreviousLimit\":5000", audit.Details, StringComparison.Ordinal);
        Assert.Contains("\"NewLimit\":7500.5", audit.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Credit_limit_can_be_lowered_below_the_outstanding_balance()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        int customerId = await ReadId(await CreateCustomer(shopkeeper, "Owes Money", "9444455555"));
        await SetOutstanding(customerId, 1500m);

        HttpResponseMessage response = await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 1000 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1500m, body.GetProperty("outstanding").GetDecimal());
        Assert.Equal(-500m, body.GetProperty("availableCredit").GetDecimal());
    }

    [Fact]
    public async Task Shopkeeper_blocks_and_unblocks_a_customer()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        int customerId = await ReadId(await CreateCustomer(shopkeeper, "Blockable", "9555566666"));

        HttpResponseMessage blocked = await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/status", new { status = "BLOCKED" });
        HttpResponseMessage unblocked = await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/status", new { status = "ACTIVE" });
        HttpResponseMessage inactive = await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/status", new { status = "INACTIVE" });

        Assert.Equal("BLOCKED", (await blocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        Assert.Equal("ACTIVE", (await unblocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        Assert.Equal("INACTIVE", (await inactive.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("{\"status\":\"FROZEN\"}")]
    [InlineData("{\"status\":1}")]
    [InlineData("{}")]
    public async Task Invalid_status_values_return_400(string json)
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        int customerId = await ReadId(await CreateCustomer(shopkeeper, "Status Check", "9666677777"));

        HttpResponseMessage response = await shopkeeper.PatchAsync(
            $"/api/customers/{customerId}/status", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_customer_sees_only_their_own_record_read_only_even_when_blocked()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        (int ownId, string email) = await TestApi.RegisterCustomerAsync(shopkeeper);
        int otherId = await ReadId(await CreateCustomer(shopkeeper, "Other Record", "9777799999"));
        await shopkeeper.PatchAsJsonAsync($"/api/customers/{ownId}/status", new { status = "BLOCKED" });

        JsonElement other = await shopkeeper.GetFromJsonAsync<JsonElement>($"/api/customers/{otherId}");
        Assert.True(other.GetProperty("hasLoginAccount").GetBoolean());

        using HttpClient customer = await TestApi.ActivateCustomerLoginAsync(factory, email);
        // Read-only: a customer cannot change their own record, limit or status.
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PutAsJsonAsync($"/api/customers/{ownId}", new { name = "X", phone = "9876543210" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PatchAsJsonAsync($"/api/customers/{ownId}/credit-limit", new { creditLimit = 99999 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PatchAsJsonAsync($"/api/customers/{ownId}/status", new { status = "ACTIVE" })).StatusCode);
        HttpResponseMessage own = await customer.GetAsync($"/api/customers/{ownId}");
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal("BLOCKED", (await own.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await customer.GetAsync($"/api/customers/{otherId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/customers")).StatusCode);
    }

    [Fact]
    public async Task Unknown_customer_returns_404_problem_details()
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);

        HttpResponseMessage response = await shopkeeper.GetAsync("/api/customers/987654");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private static Task<HttpResponseMessage> CreateCustomer(HttpClient client, string name, string phone)
    {
        return client.PostAsJsonAsync("/api/customers",
            new { name, phone, creditLimit = 5000, email = TestApi.NewCustomerEmail(), password = TestApi.CustomerPassword });
    }

    private async Task<int> CreateCustomerAsShopkeeper(string name, string phone)
    {
        using HttpClient shopkeeper = await factory.CreateClientAsAsync(UserRoles.Shopkeeper);
        return await ReadId(await CreateCustomer(shopkeeper, name, phone));
    }

    private static async Task<int> ReadId(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("customerId").GetInt32();
    }

    private async Task SetOutstanding(int customerId, decimal outstanding)
    {
        // Arranges the balance directly so these customer-management tests do not depend on the sale workflow.
        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Customer customer = await db.Customers.SingleAsync(c => c.Id == customerId);
        db.Entry(customer).Property(c => c.OutstandingBalance).CurrentValue = outstanding;
        await db.SaveChangesAsync();
    }
}
