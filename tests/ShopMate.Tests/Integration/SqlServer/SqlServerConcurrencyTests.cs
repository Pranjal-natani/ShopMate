using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Entities;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;

namespace ShopMate.Tests.Integration.SqlServer;

/// <summary>Simultaneous requests against real SQL Server row versions, locks and unique indexes.</summary>
public sealed class SqlServerConcurrencyTests(SqlServerFixture fixture) : SqlServerTestBase(fixture)
{
    [SqlServerFact]
    public async Task Concurrent_sales_never_exceed_the_available_credit()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 1000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 300m, "PIECE");

            HttpResponseMessage[] responses = await InParallelAsync(10, _ => TestApi.RecordSaleAsync(shopkeeper, customer, (product, 1m)));

            AssertOnly(responses, HttpStatusCode.Created, HttpStatusCode.Conflict, HttpStatusCode.BadRequest);
            int committed = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
            Assert.InRange(committed, 1, 3); // 3 x 300 fits into 1000, a 4th never does
            Assert.Equal(committed, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditSales WHERE CustomerId = {customer}"));
            Assert.Equal(committed * 300m, await OutstandingAsync(customer));

            // Retrying until the limit is reached never goes beyond it.
            while ((await TestApi.RecordSaleAsync(shopkeeper, customer, (product, 1m))).StatusCode == HttpStatusCode.Created)
            {
            }

            Assert.Equal(900m, await OutstandingAsync(customer));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Concurrent_payments_never_overpay()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 250m, "PIECE");
            for (int i = 0; i < 4; i++)
            {
                await SaleAsync(shopkeeper, customer, (product, 1m)); // 1000.00 outstanding over 4 sales
            }

            HttpResponseMessage[] responses = await InParallelAsync(10, _ => TestApi.RecordPaymentAsync(shopkeeper, customer, 300m));

            AssertOnly(responses, HttpStatusCode.Created, HttpStatusCode.Conflict, HttpStatusCode.BadRequest);
            int committed = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
            Assert.InRange(committed, 1, 3); // a 4th payment of 300 would exceed the 1000 owed
            decimal paid = await Db.ScalarAsync<decimal>($"SELECT ISNULL(SUM(Amount), 0) FROM Payments WHERE CustomerId = {customer}");
            Assert.Equal(committed * 300m, paid);
            Assert.Equal(1000m - paid, await OutstandingAsync(customer));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Simultaneous_duplicate_sale_requests_create_one_sale()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 12.5m, "PIECE");
            string key = TestApi.NewKey();
            object body = new { customerId = customer, items = new[] { new { productId = product, quantity = 2 } } };

            HttpResponseMessage[] responses = await InParallelAsync(8, _ => TestApi.SendJsonAsync(shopkeeper, "/api/sales", body, key));

            AssertOnly(responses, HttpStatusCode.Created);
            int[] ids = await Task.WhenAll(responses.Select(async r => (await JsonAsync(r)).GetProperty("saleId").GetInt32()));
            Assert.Single(ids.Distinct());
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditSales WHERE IdempotencyKey = '{key}'"));
            Assert.Equal(25m, await OutstandingAsync(customer));
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Notifications WHERE CreditSaleId = {ids[0]}"));
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM AuditLogs WHERE Action = 'CreditSale.Created' AND EntityId = '{ids[0]}'"));
            Assert.Equal(responses.Length - 1, responses.Count(r => r.Headers.TryGetValues("Idempotent-Replayed", out _)));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Simultaneous_duplicate_payment_requests_create_one_payment()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
            await SaleAsync(shopkeeper, customer, (product, 3m));
            string key = TestApi.NewKey();
            object body = new { customerId = customer, amount = 120m, method = "UPI" };

            HttpResponseMessage[] responses = await InParallelAsync(8, _ => TestApi.SendJsonAsync(shopkeeper, "/api/payments", body, key));

            AssertOnly(responses, HttpStatusCode.Created);
            int[] ids = await Task.WhenAll(responses.Select(async r => (await JsonAsync(r)).GetProperty("paymentId").GetInt32()));
            Assert.Single(ids.Distinct());
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Payments WHERE IdempotencyKey = '{key}'"));
            Assert.Equal(180m, await OutstandingAsync(customer));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Idempotency_keys_are_case_sensitive_and_a_reused_key_with_another_payload_is_rejected()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 10m, "PIECE");
            string key = "Case-Key-" + Guid.NewGuid().ToString("N");

            HttpResponseMessage first = await TestApi.SendJsonAsync(shopkeeper, "/api/sales",
                new { customerId = customer, items = new[] { new { productId = product, quantity = 1 } } }, key);
            HttpResponseMessage otherCase = await TestApi.SendJsonAsync(shopkeeper, "/api/sales",
                new { customerId = customer, items = new[] { new { productId = product, quantity = 2 } } }, key.ToLowerInvariant());
            HttpResponseMessage reused = await TestApi.SendJsonAsync(shopkeeper, "/api/sales",
                new { customerId = customer, items = new[] { new { productId = product, quantity = 3 } } }, key);

            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
            Assert.Equal(HttpStatusCode.Created, otherCase.StatusCode);
            Assert.NotEqual((await JsonAsync(first)).GetProperty("saleId").GetInt32(), (await JsonAsync(otherCase)).GetProperty("saleId").GetInt32());
            Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
            Assert.Equal(30m, await OutstandingAsync(customer));
        }
    }

    [SqlServerFact]
    public async Task Customer_row_version_rejects_a_stale_update()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        int customerId;
        using (shopkeeper)
        {
            customerId = await TestApi.CreateCustomerAsync(shopkeeper, 1000m);
        }

        using IServiceScope first = Factory.Services.CreateScope();
        using IServiceScope second = Factory.Services.CreateScope();
        ShopMateDbContext firstDb = first.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        ShopMateDbContext secondDb = second.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        Customer stale = await firstDb.Customers.SingleAsync(c => c.Id == customerId);
        Customer fresh = await secondDb.Customers.SingleAsync(c => c.Id == customerId);

        fresh.CreditLimit = 2000m;
        await second.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        stale.CreditLimit = 50m;

        await Assert.ThrowsAsync<ConflictException>(() => first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        Assert.Equal(2000m, await Db.ScalarAsync<decimal>($"SELECT CreditLimit FROM Customers WHERE Id = {customerId}"));

        // Restore the value recorded in the credit-limit history (this test bypassed the service on purpose).
        await Db.ExecuteAsync($"UPDATE Customers SET CreditLimit = 1000 WHERE Id = {customerId}");
    }

    [SqlServerFact]
    public async Task Concurrent_credit_limit_changes_each_get_one_history_entry()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 1000m);

            HttpResponseMessage[] responses = await InParallelAsync(8, i =>
                shopkeeper.PatchAsJsonAsync($"/api/customers/{customer}/credit-limit", new { creditLimit = 2000 + i }));

            AssertOnly(responses, HttpStatusCode.OK, HttpStatusCode.Conflict);
            int committed = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
            Assert.Equal(committed, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditLimitHistory WHERE CustomerId = {customer} AND PreviousCreditLimit IS NOT NULL"));
            Assert.Equal(committed, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM AuditLogs WHERE Action = 'Customer.CreditLimitChanged' AND EntityId = '{customer}'"));
            // Each entry's previous value is the previous entry's new value.
            Assert.Equal(0, await Db.ScalarAsync<int>(
                $"WITH h AS (SELECT PreviousCreditLimit, LAG(NewCreditLimit) OVER (ORDER BY ChangedAt, Id) AS PriorNew FROM CreditLimitHistory WHERE CustomerId = {customer}) " +
                "SELECT COUNT(*) FROM h WHERE PriorNew IS NOT NULL AND PreviousCreditLimit <> PriorNew"));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Product_deactivation_waits_for_a_sale_in_progress_and_later_sales_are_rejected()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 40m, "PIECE");
            Factory.Hooks.PauseWhen = db => db.ChangeTracker.Entries<CreditSale>().Any(e => e.State == EntityState.Added);

            Task<HttpResponseMessage> sale = TestApi.RecordSaleAsync(shopkeeper, customer, (product, 2m));
            await Factory.Hooks.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30)); // the sale has read the product
            Task<HttpResponseMessage> deactivate = shopkeeper.PostAsync($"/api/products/{product}/deactivate", null);

            // The sale's transaction still holds the product row: the deactivation must wait for it.
            Assert.NotSame(deactivate, await Task.WhenAny(deactivate, Task.Delay(TimeSpan.FromSeconds(2))));
            Factory.Hooks.Release.TrySetResult();

            Assert.Equal(HttpStatusCode.Created, (await sale).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await deactivate).StatusCode);
            Assert.False(await Db.ScalarAsync<bool>($"SELECT IsActive FROM Products WHERE Id = {product}"));
            HttpResponseMessage after = await TestApi.RecordSaleAsync(shopkeeper, customer, (product, 1m));
            Assert.Equal(HttpStatusCode.BadRequest, after.StatusCode);
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Price_change_waits_for_a_sale_in_progress_which_keeps_the_price_it_read()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
            string name = "Rice " + Guid.NewGuid().ToString("N")[..8];
            int product = await TestApi.CreateProductAsync(shopkeeper, 40m, "KG", name);
            Factory.Hooks.PauseWhen = db => db.ChangeTracker.Entries<CreditSale>().Any(e => e.State == EntityState.Added);

            Task<HttpResponseMessage> sale = TestApi.RecordSaleAsync(shopkeeper, customer, (product, 1.5m));
            await Factory.Hooks.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Task<HttpResponseMessage> reprice = shopkeeper.PutAsJsonAsync($"/api/products/{product}", new { name, unit = "KG", sellingPrice = 55m });

            Assert.NotSame(reprice, await Task.WhenAny(reprice, Task.Delay(TimeSpan.FromSeconds(2))));
            Factory.Hooks.Release.TrySetResult();

            JsonElement recorded = await TestApi.ReadCreatedAsync(await sale);
            Assert.Equal(HttpStatusCode.OK, (await reprice).StatusCode);
            int saleId = recorded.GetProperty("saleId").GetInt32();
            Assert.Equal(40m, await Db.ScalarAsync<decimal>($"SELECT UnitPrice FROM CreditSaleItems WHERE CreditSaleId = {saleId}"));
            Assert.Equal(60m, await Db.ScalarAsync<decimal>($"SELECT TotalAmount FROM CreditSales WHERE Id = {saleId}"));

            int next = await SaleAsync(shopkeeper, customer, (product, 1m));
            Assert.Equal(55m, await Db.ScalarAsync<decimal>($"SELECT UnitPrice FROM CreditSaleItems WHERE CreditSaleId = {next}"));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Simultaneous_initial_shopkeeper_requests_create_exactly_one_account()
    {
        // The host initialized the shop at startup without a Shopkeeper (SqlServerFixture / ShopMateApiFactory).
        using HttpClient admin = Factory.CreateClient(await Factory.LoginAsync(ShopMateApiFactory.AdminEmail, ShopMateApiFactory.AdminPassword));
        string marker = Guid.NewGuid().ToString("N")[..8];

        HttpResponseMessage[] responses = await InParallelAsync(6, i => admin.PostAsJsonAsync("/api/admin/shopkeeper",
            new { fullName = $"Owner {marker} {i}", email = $"owner-{marker}-{i}@shopmate.test", password = "Owner12345" }));

        AssertOnly(responses, HttpStatusCode.Created, HttpStatusCode.Conflict);
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        // The losing requests' accounts were rolled back with their transactions.
        Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM AspNetUsers WHERE Email LIKE 'owner-{marker}-%'"));
        Assert.Equal(1, await Db.ScalarAsync<int>(
            $"SELECT COUNT(*) FROM Shops s JOIN AspNetUsers u ON u.Id = s.ShopkeeperUserId WHERE u.Email LIKE 'owner-{marker}-%'"));
        Assert.Equal(1, await Db.ScalarAsync<int>("SELECT COUNT(*) FROM AuditLogs WHERE Action = 'Shop.InitialShopkeeperCreated'"));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/admin/shopkeeper",
            new { fullName = "Late", email = $"late-{marker}@shopmate.test", password = "Owner12345" })).StatusCode);

        // Simultaneous recovery requests (password resets and reactivations) leave one consistent account:
        // each request succeeds or gets 409, the shop still points at it, and exactly one of the passwords works.
        int shopkeeperId = await Db.ScalarAsync<int>("SELECT ShopkeeperUserId FROM Shops");
        string email = await Db.ScalarAsync<string>($"SELECT Email FROM AspNetUsers WHERE Id = {shopkeeperId}");
        HttpResponseMessage[] recovery = await InParallelAsync(6, i => i % 2 == 0
            ? admin.PostAsJsonAsync("/api/admin/shopkeeper/reset-password", new { newPassword = $"Recover{i}Pass" })
            : admin.PostAsync("/api/admin/shopkeeper/activate", null));
        AssertOnly(recovery, HttpStatusCode.OK, HttpStatusCode.Conflict);
        Assert.Equal(shopkeeperId, await Db.ScalarAsync<int>("SELECT ShopkeeperUserId FROM Shops"));
        int working = 0;
        foreach (int i in new[] { 0, 2, 4 })
        {
            using HttpClient anonymous = Factory.CreateClient();
            if ((await anonymous.PostAsJsonAsync("/api/auth/login", new { email, password = $"Recover{i}Pass" })).StatusCode == HttpStatusCode.OK)
            {
                working++;
            }
        }

        Assert.Equal(1, working);
    }

    [SqlServerFact]
    public async Task A_second_application_instance_sees_the_initialized_shop_and_the_password_change_state()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            (int customerId, string email) = await TestApi.RegisterCustomerAsync(shopkeeper);
            Assert.True(await Db.ScalarAsync<bool>($"SELECT u.MustChangePassword FROM AspNetUsers u JOIN Customers c ON c.UserId = u.Id WHERE c.Id = {customerId}"));

            // A separate host on the same database (another instance, or the application after a restart) starts with
            // its own, empty initialization state and must read the real state from SQL Server.
            await using SqlServerApiFactory second = new(SqlServerFixture.ConnectionString!);
            TestUser staff = await second.CreateUserAsync(ShopMate.Business.Auth.UserRoles.Staff);
            using HttpClient staffOnSecond = second.CreateClient(await second.LoginAsync(staff.Email, staff.Password));
            Assert.Equal(HttpStatusCode.OK, (await staffOnSecond.GetAsync("/api/products")).StatusCode);

            // The customer's first login on the second instance is still restricted until the password is changed there.
            using HttpClient customerOnSecond = await TestApi.ActivateCustomerLoginAsync(second, email);
            Assert.Equal(HttpStatusCode.OK, (await customerOnSecond.GetAsync("/api/customers/me")).StatusCode);
            Assert.False(await Db.ScalarAsync<bool>($"SELECT u.MustChangePassword FROM AspNetUsers u JOIN Customers c ON c.UserId = u.Id WHERE c.Id = {customerId}"));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Overlapping_due_date_runs_create_each_reminder_once_and_none_for_paid_sales()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 10m, "PIECE");
            // Two sales that are fully paid, then one that stays open.
            int paidFirst = await SaleAsync(shopkeeper, customer, (product, 3m));
            int paidSecond = await SaleAsync(shopkeeper, customer, (product, 1m));
            await PaymentAsync(shopkeeper, customer, 40m);
            int open = await SaleAsync(shopkeeper, customer, (product, 2m));

            DateTimeOffset start = Factory.Clock.Now;
            try
            {
                Factory.Clock.AdvanceDays(5); // the open sale is now due in 2 days
                await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(Factory.RunDueDateCheckAsync)));
                Factory.Clock.AdvanceDays(3); // now 1 day overdue
                await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(Factory.RunDueDateCheckAsync)));
            }
            finally
            {
                Factory.Clock.Now = start;
            }

            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Notifications WHERE CreditSaleId = {open} AND Type = 'DueSoon'"));
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Notifications WHERE CreditSaleId = {open} AND Type = 'Overdue'"));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Notifications WHERE CreditSaleId IN ({paidFirst}, {paidSecond}) AND Type IN ('DueSoon', 'Overdue')"));
            Assert.Equal(0, await Db.ScalarAsync<int>(
                "SELECT COUNT(*) FROM (SELECT CreditSaleId, Type FROM Notifications WHERE CreditSaleId IS NOT NULL GROUP BY CreditSaleId, Type HAVING COUNT(*) > 1) d"));
        }
    }
}
