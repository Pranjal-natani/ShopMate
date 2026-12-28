using System.Net;
using System.Net.Http.Json;

using Microsoft.EntityFrameworkCore;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;

namespace ShopMate.Tests.Integration.SqlServer;

/// <summary>
/// A failure in any part of a financial operation rolls back every part of it on SQL Server. The failures are
/// injected in the save that contains the audit entry or notification, which runs after the sale or payment rows
/// were already written in the same transaction.
/// </summary>
public sealed class SqlServerTransactionTests(SqlServerFixture fixture) : SqlServerTestBase(fixture)
{
    [SqlServerFact]
    public async Task Failed_audit_entry_rolls_back_the_whole_sale()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 25m, "PIECE");
            Factory.Hooks.FailWhen = db => db.ChangeTracker.Entries<AuditLog>()
                .Any(e => e.State == EntityState.Added && e.Entity.Action == "CreditSale.Created");

            HttpResponseMessage response = await TestApi.RecordSaleAsync(shopkeeper, customer, (product, 2m));
            Factory.Hooks.Reset();

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditSales WHERE CustomerId = {customer}"));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditSaleItems WHERE ProductId = {product}"));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Notifications WHERE CustomerId = {customer}"));
            Assert.Equal(0m, await OutstandingAsync(customer));

            // The sale works once the failure is gone.
            Assert.Equal(HttpStatusCode.Created, (await TestApi.RecordSaleAsync(shopkeeper, customer, (product, 2m))).StatusCode);
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Failed_notification_rolls_back_the_whole_payment()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
            int first = await SaleAsync(shopkeeper, customer, (product, 1m));
            int second = await SaleAsync(shopkeeper, customer, (product, 1m));
            Factory.Hooks.FailWhen = db => db.ChangeTracker.Entries<Notification>()
                .Any(e => e.State == EntityState.Added && e.Entity.Type == NotificationType.PaymentRecorded);

            HttpResponseMessage response = await TestApi.RecordPaymentAsync(shopkeeper, customer, 150m);
            Factory.Hooks.Reset();

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Payments WHERE CustomerId = {customer}"));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM PaymentAllocations WHERE CustomerId = {customer}"));
            Assert.Equal(0m, await Db.ScalarAsync<decimal>($"SELECT SUM(PaidAmount) FROM CreditSales WHERE Id IN ({first}, {second})"));
            Assert.Equal(2, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditSales WHERE Id IN ({first}, {second}) AND Status = 'Unpaid'"));
            Assert.Equal(200m, await OutstandingAsync(customer));

            // FIFO on SQL Server once it succeeds: the older sale is settled first.
            await PaymentAsync(shopkeeper, customer, 150m);
            Assert.Equal("Paid", await Db.ScalarAsync<string>($"SELECT Status FROM CreditSales WHERE Id = {first}"));
            Assert.Equal(50m, await Db.ScalarAsync<decimal>($"SELECT PaidAmount FROM CreditSales WHERE Id = {second}"));
            Assert.Equal("PartiallyPaid", await Db.ScalarAsync<string>($"SELECT Status FROM CreditSales WHERE Id = {second}"));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Failed_customer_registration_leaves_neither_the_customer_nor_the_login()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            string email = TestApi.NewCustomerEmail();
            string name = "Rollback " + Guid.NewGuid().ToString("N")[..8];
            // Fails the last save of the registration, after the login account and the customer row were written.
            Factory.Hooks.FailWhen = db => db.ChangeTracker.Entries<AuditLog>()
                .Any(e => e.State == EntityState.Added && e.Entity.Action == "Customer.Created");

            HttpResponseMessage response = await shopkeeper.PostAsJsonAsync("/api/customers",
                new { name, phone = "9876543210", creditLimit = 100, email, password = TestApi.CustomerPassword });
            Factory.Hooks.Reset();

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Customers WHERE Name = '{name}'"));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM AspNetUsers WHERE Email = '{email}'"));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM AuditLogs WHERE Details LIKE '%{email}%'"));

            // The same registration succeeds afterwards (the email was not consumed) and the customer can log in.
            HttpResponseMessage retry = await shopkeeper.PostAsJsonAsync("/api/customers",
                new { name, phone = "9876543210", creditLimit = 100, email, password = TestApi.CustomerPassword });
            Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
            Assert.False(string.IsNullOrEmpty(await Factory.LoginAsync(email, TestApi.CustomerPassword)));
            Assert.Equal(1, await Db.ScalarAsync<int>(
                $"SELECT COUNT(*) FROM Customers c JOIN AspNetUsers u ON u.Id = c.UserId WHERE c.Name = '{name}' AND u.Email = '{email}'"));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Failed_history_entry_rolls_back_the_credit_limit_change()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 500m);
            Factory.Hooks.FailWhen = db => db.ChangeTracker.Entries<CreditLimitHistory>()
                .Any(e => e.State == EntityState.Added && e.Entity.PreviousCreditLimit is not null);

            HttpResponseMessage response = await shopkeeper.PatchAsJsonAsync($"/api/customers/{customer}/credit-limit", new { creditLimit = 900 });
            Factory.Hooks.Reset();

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Equal(500m, await Db.ScalarAsync<decimal>($"SELECT CreditLimit FROM Customers WHERE Id = {customer}"));
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditLimitHistory WHERE CustomerId = {customer}"));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM AuditLogs WHERE Action = 'Customer.CreditLimitChanged' AND EntityId = '{customer}'"));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Failed_audit_entry_rolls_back_an_account_deactivation()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            TestUser staff = await Factory.CreateUserAsync(UserRoles.Staff);
            Factory.Hooks.FailWhen = db => db.ChangeTracker.Entries<AuditLog>()
                .Any(e => e.State == EntityState.Added && e.Entity.Action == "User.Deactivated");

            HttpResponseMessage response = await shopkeeper.PostAsync($"/api/shop/staff/{staff.Id}/deactivate", null);
            Factory.Hooks.Reset();

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.True(await Db.ScalarAsync<bool>($"SELECT IsActive FROM AspNetUsers WHERE Id = {staff.Id}"));
            // The security stamp was not rotated either: the staff member can still log in.
            Assert.False(string.IsNullOrEmpty(await Factory.LoginAsync(staff.Email, staff.Password)));
        }
    }

    [SqlServerFact]
    public async Task Complete_workflow_reconciles_and_reports_match_the_database()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            (int customer, HttpClient customerClient) = await TestApi.CreateCustomerWithLoginAsync(Factory, shopkeeper, 2000m);
            using HttpClient staff = await Factory.CreateClientAsAsync(UserRoles.Staff);
            int rice = await TestApi.CreateProductAsync(shopkeeper, 52.5m, "KG");
            int soap = await TestApi.CreateProductAsync(shopkeeper, 35m, "PIECE");

            int s1 = await SaleAsync(staff, customer, (rice, 2.25m), (soap, 3m)); // 118.13 + 105 = 223.13
            int s2 = await SaleAsync(staff, customer, (soap, 1m));                 // 35.00
            await PaymentAsync(shopkeeper, customer, 200m, "UPI");
            await PaymentAsync(shopkeeper, customer, 30m, "CASH");

            using (customerClient)
            {
                System.Text.Json.JsonElement ledger = await TestApi.ReadOkAsync(await customerClient.GetAsync($"/api/customers/{customer}/ledger"));
                Assert.Equal(28.13m, await OutstandingAsync(customer));
                Assert.Contains("28.13", ledger.GetRawText(), StringComparison.Ordinal);
                Assert.Equal(System.Net.HttpStatusCode.OK, (await customerClient.GetAsync("/api/notifications")).StatusCode);
            }

            Assert.Equal("Paid", await Db.ScalarAsync<string>($"SELECT Status FROM CreditSales WHERE Id = {s1}"));
            Assert.Equal(6.87m, await Db.ScalarAsync<decimal>($"SELECT PaidAmount FROM CreditSales WHERE Id = {s2}"));

            string date = TestApi.Date(TestClock.StartDate);
            System.Text.Json.JsonElement details = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/reports/details?from={date}&to={date}"));
            System.Text.Json.JsonElement summary = await TestApi.ReadOkAsync(await shopkeeper.GetAsync($"/api/reports/summary?from={date}&to={date}"));
            Assert.Equal(await Db.ScalarAsync<decimal>($"SELECT SUM(TotalAmount) FROM CreditSales WHERE SaleDate = '{date}'"), details.GetProperty("salesTotal").GetDecimal());
            Assert.Equal(await Db.ScalarAsync<decimal>($"SELECT SUM(Amount) FROM Payments WHERE PaymentDate = '{date}'"), details.GetProperty("paymentsTotal").GetDecimal());
            Assert.Equal(await Db.ScalarAsync<decimal>("SELECT SUM(OutstandingBalance) FROM Customers"), details.GetProperty("outstandingTotal").GetDecimal());
            // The summary endpoint (SQL aggregates) and the export data (rows) agree.
            foreach (string field in new[] { "totalSales", "salesCount", "paymentsReceived", "cashReceived", "upiReceived", "totalOutstanding", "overdueOutstanding" })
            {
                Assert.Equal(summary.GetProperty(field).GetDecimal(), details.GetProperty("summary").GetProperty(field).GetDecimal());
            }

            HttpResponseMessage pdf = await shopkeeper.GetAsync($"/api/reports/export?format=pdf&from={date}&to={date}");
            HttpResponseMessage xlsx = await shopkeeper.GetAsync($"/api/reports/export?format=xlsx&report=payments&from={date}&to={date}");
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
            Assert.Equal($"ShopMate_All_{date}_{date}.pdf", pdf.Content.Headers.ContentDisposition?.FileNameStar ?? pdf.Content.Headers.ContentDisposition?.FileName);
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..5]));
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsx.Content.Headers.ContentType?.MediaType);

            await Db.AssertReconciledAsync();
        }
    }
}
