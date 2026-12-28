using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Data.Database;

namespace ShopMate.Tests.Integration;

public class CreditLimitHistoryApiTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    [Fact]
    public async Task History_records_first_assignment_and_each_change_newest_first()
    {
        TestUser shopkeeperUser = await factory.CreateUserAsync(UserRoles.Shopkeeper);
        using HttpClient shopkeeper = factory.CreateClient(await factory.LoginAsync(shopkeeperUser.Email, shopkeeperUser.Password));
        DateTime shopNow = factory.Clock.Now.UtcDateTime; // history times follow the shop clock
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);

        await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 7500 });
        await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 7500.00 }); // unchanged
        await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 2000.50 });

        JsonElement history = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/customers/{customerId}/credit-limit-history"));
        JsonElement[] items = history.GetProperty("items").EnumerateArray().ToArray();

        Assert.Equal(3, history.GetProperty("totalCount").GetInt32());
        Assert.Equal((1, 20, 1), (history.GetProperty("page").GetInt32(), history.GetProperty("pageSize").GetInt32(), history.GetProperty("totalPages").GetInt32()));
        Assert.Equal([2000.50m, 7500m, 5000m], items.Select(i => i.GetProperty("newCreditLimit").GetDecimal()));
        Assert.Equal(7500m, items[0].GetProperty("previousCreditLimit").GetDecimal());
        Assert.Equal(5000m, items[1].GetProperty("previousCreditLimit").GetDecimal());
        Assert.Equal(JsonValueKind.Null, items[2].GetProperty("previousCreditLimit").ValueKind); // first assignment
        Assert.All(items, i =>
        {
            Assert.Equal(shopkeeperUser.Id, i.GetProperty("changedByUserId").GetInt32());
            Assert.Equal("Test Shopkeeper", i.GetProperty("changedByName").GetString());
            DateTime changedAt = i.GetProperty("changedAt").GetDateTime();
            Assert.Equal(DateTimeKind.Utc, changedAt.Kind);
            Assert.Equal(shopNow, changedAt);
        });
        Assert.True(items[0].GetProperty("changedAt").GetDateTime() >= items[1].GetProperty("changedAt").GetDateTime());
    }

    [Fact]
    public async Task History_is_paginated()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 100m);
        for (int limit = 101; limit <= 104; limit++)
        {
            await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = limit });
        }

        JsonElement page1 = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/customers/{customerId}/credit-limit-history?page=1&pageSize=2"));
        JsonElement page3 = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/customers/{customerId}/credit-limit-history?page=3&pageSize=2"));
        JsonElement beyond = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/customers/{customerId}/credit-limit-history?page=9&pageSize=2"));

        Assert.Equal((5, 3), (page1.GetProperty("totalCount").GetInt32(), page1.GetProperty("totalPages").GetInt32()));
        Assert.Equal([104m, 103m], page1.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("newCreditLimit").GetDecimal()));
        Assert.Equal([100m], page3.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("newCreditLimit").GetDecimal()));
        Assert.Equal(0, beyond.GetProperty("items").GetArrayLength());
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    [InlineData("page=abc")]
    public async Task Invalid_paging_returns_400(string query)
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);

        Assert.Equal(HttpStatusCode.BadRequest, (await shopkeeper.GetAsync($"/api/customers/{customerId}/credit-limit-history?{query}")).StatusCode);
    }

    [Fact]
    public async Task Only_the_shopkeeper_can_view_history_and_only_the_shopkeeper_can_change_limits()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        (int customerId, HttpClient customer) = await TestApi.CreateCustomerWithLoginAsync(factory, shopkeeper);
        using HttpClient staff = await factory.CreateClientAsAsync(UserRoles.Staff);
        using HttpClient admin = factory.CreateClient(await factory.LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword));
        using HttpClient anonymous = factory.CreateClient();
        string url = $"/api/customers/{customerId}/credit-limit-history";

        using (customer)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(url)).StatusCode); // BRD: viewed by the Shopkeeper
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(url)).StatusCode);

            foreach (HttpClient notAllowed in new[] { staff, customer, admin })
            {
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await notAllowed.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 99999 })).StatusCode);
            }
        }

        JsonElement history = await TestApi.ReadOkAsync(await shopkeeper.GetAsync(url));
        Assert.Equal(1, history.GetProperty("totalCount").GetInt32()); // only the registration entry
        Assert.Equal(HttpStatusCode.NotFound, (await shopkeeper.GetAsync("/api/customers/987654/credit-limit-history")).StatusCode);
    }

    [Fact]
    public async Task Rejected_limit_changes_create_no_history()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 500m);

        Assert.Equal(HttpStatusCode.BadRequest, (await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = -1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 10.555 })).StatusCode);

        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Assert.Equal(1, await db.CreditLimitHistory.CountAsync(h => h.CustomerId == customerId));
        Assert.Equal(500m, (await db.Customers.SingleAsync(c => c.Id == customerId)).CreditLimit);
    }
}

/// <summary>Host whose database rejects every credit-limit change entry, to prove the change is all-or-nothing.</summary>
public sealed class FailingHistoryApiFactory : ShopMateApiFactory
{
    protected override void ConfigureDbContext(DbContextOptionsBuilder options)
    {
        options.AddInterceptors(new FailOnCreditLimitChangeInterceptor());
    }

    private sealed class FailOnCreditLimitChangeInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            bool changeEntry = eventData.Context!.ChangeTracker.Entries<CreditLimitHistory>()
                .Any(e => e.State == EntityState.Added && e.Entity.PreviousCreditLimit is not null);
            return changeEntry
                ? throw new InvalidOperationException("Simulated failure while saving the credit-limit history entry.")
                : base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}

public class CreditLimitHistoryRollbackTests(FailingHistoryApiFactory factory) : IClassFixture<FailingHistoryApiFactory>
{
    [Fact]
    public async Task When_the_history_entry_cannot_be_saved_the_new_limit_is_not_saved_either()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper, 500m);

        HttpResponseMessage response = await shopkeeper.PatchAsJsonAsync($"/api/customers/{customerId}/credit-limit", new { creditLimit = 900 });

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Assert.Equal(500m, (await db.Customers.SingleAsync(c => c.Id == customerId)).CreditLimit);
        Assert.Equal(1, await db.CreditLimitHistory.CountAsync(h => h.CustomerId == customerId));
        Assert.Equal(0, await db.AuditLogs.CountAsync(a => a.Action == "Customer.CreditLimitChanged" && a.EntityId == customerId.ToString()));
    }
}
