using System.Net;

using Microsoft.EntityFrameworkCore;

using ShopMate.Business.Entities;
using ShopMate.Business.Enums;

using static ShopMate.Tests.Integration.FinancialApi;

namespace ShopMate.Tests.Integration.SqlServer;

/// <summary>
/// Sale corrections and payment reversals on real SQL Server: simultaneous operations, rollback of failed operations
/// and the new database constraints. Runs on the temporary ShopMateDb_Test database only.
/// </summary>
public sealed class SqlServerFinancialCorrectionTests(SqlServerFixture fixture) : SqlServerTestBase(fixture)
{
    [SqlServerFact]
    public async Task A_payment_committed_while_a_correction_is_in_progress_makes_the_correction_fail_cleanly()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
            int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
            int sale = await SaleAsync(shopkeeper, customer, (rice, 50m)); // 5000.00
            Factory.Hooks.PauseWhen = db => db.ChangeTracker.Entries<CreditSaleCorrection>().Any(e => e.State == EntityState.Added);

            Task<HttpResponseMessage> correction = CorrectSaleAsync(shopkeeper, sale, 0, "Should be 5 kg", (rice, 5m, null));
            await Factory.Hooks.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30)); // the correction has read the sale
            HttpResponseMessage payment = await TestApi.RecordPaymentAsync(shopkeeper, customer, 4800m);
            Factory.Hooks.Release.TrySetResult();

            Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await correction).StatusCode);
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT CorrectionCount FROM CreditSales WHERE Id = {sale}"));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditSaleCorrections WHERE CreditSaleId = {sale}"));
            Assert.Equal(200m, await OutstandingAsync(customer));
            await Db.AssertReconciledAsync();

            // Retried with the current state, the correction is refused for the right reason (below the amount paid).
            Assert.Equal(HttpStatusCode.BadRequest, (await CorrectSaleAsync(shopkeeper, sale, 0, "Should be 5 kg", (rice, 5m, null))).StatusCode);
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task A_correction_committed_while_a_payment_is_in_progress_makes_the_payment_fail_cleanly()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
            int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
            int sale = await SaleAsync(shopkeeper, customer, (rice, 50m)); // 5000.00
            Factory.Hooks.PauseWhen = db => db.ChangeTracker.Entries<Payment>().Any(e => e.State == EntityState.Added);

            Task<HttpResponseMessage> payment = TestApi.RecordPaymentAsync(shopkeeper, customer, 4800m);
            await Factory.Hooks.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30)); // the payment has planned its allocation
            HttpResponseMessage correction = await CorrectSaleAsync(shopkeeper, sale, 0, "Should be 5 kg", (rice, 5m, null));
            Factory.Hooks.Release.TrySetResult();

            Assert.Equal(HttpStatusCode.OK, correction.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await payment).StatusCode); // would otherwise overpay the corrected 500.00
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Payments WHERE CustomerId = {customer}"));
            Assert.Equal(500m, await OutstandingAsync(customer));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task A_payment_committed_while_a_reversal_is_in_progress_makes_the_reversal_fail_cleanly()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
            await SaleAsync(shopkeeper, customer, (product, 10m)); // 1000.00
            int first = await PaymentAsync(shopkeeper, customer, 400m);
            Factory.Hooks.PauseWhen = db => db.ChangeTracker.Entries<Notification>()
                .Any(e => e.State == EntityState.Added && e.Entity.Type == NotificationType.PaymentReversed);

            Task<HttpResponseMessage> reversal = ReversePaymentAsync(shopkeeper, first, "Wrong amount");
            await Factory.Hooks.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            HttpResponseMessage second = await TestApi.RecordPaymentAsync(shopkeeper, customer, 300m);
            Factory.Hooks.Release.TrySetResult();

            Assert.Equal(HttpStatusCode.Created, second.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await reversal).StatusCode);
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Payments WHERE Id = {first} AND ReversedAt IS NOT NULL"));
            Assert.Equal(300m, await OutstandingAsync(customer));
            await Db.AssertReconciledAsync();

            // Retried, the reversal succeeds and restores exactly the first payment.
            Assert.Equal(HttpStatusCode.OK, (await ReversePaymentAsync(shopkeeper, first, "Wrong amount")).StatusCode);
            Assert.Equal(700m, await OutstandingAsync(customer));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Simultaneous_reversals_of_one_payment_reverse_it_exactly_once()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
            await SaleAsync(shopkeeper, customer, (product, 3m));
            await SaleAsync(shopkeeper, customer, (product, 3m));
            int payment = await PaymentAsync(shopkeeper, customer, 500m);

            HttpResponseMessage[] responses = await InParallelAsync(8, _ => ReversePaymentAsync(shopkeeper, payment, "Duplicate entry"));

            AssertOnly(responses, HttpStatusCode.OK, HttpStatusCode.Conflict);
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Equal(600m, await OutstandingAsync(customer));
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Notifications WHERE PaymentId = {payment} AND Type = 'PaymentReversed'"));
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM AuditLogs WHERE Action = 'Payment.Reversed' AND EntityId = '{payment}'"));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Simultaneous_corrections_from_the_same_view_apply_only_one()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
            int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
            int sale = await SaleAsync(shopkeeper, customer, (rice, 10m));

            HttpResponseMessage[] responses = await InParallelAsync(6, i => CorrectSaleAsync(shopkeeper, sale, 0, $"Correction {i}", (rice, 1m + i, null)));

            AssertOnly(responses, HttpStatusCode.OK, HttpStatusCode.Conflict);
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT CorrectionCount FROM CreditSales WHERE Id = {sale}"));
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditSaleCorrections WHERE CreditSaleId = {sale}"));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Mixed_simultaneous_payments_corrections_and_reversals_keep_every_balance_consistent()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 20000m);
            int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
            int s1 = await SaleAsync(shopkeeper, customer, (rice, 20m));
            int s2 = await SaleAsync(shopkeeper, customer, (rice, 20m));
            int p1 = await PaymentAsync(shopkeeper, customer, 500m);

            HttpResponseMessage[] responses = await InParallelAsync(12, i => (i % 4) switch
            {
                0 => TestApi.RecordPaymentAsync(shopkeeper, customer, 700m),
                1 => CorrectSaleAsync(shopkeeper, s2, 0, "Fewer bags", (rice, 15m, null)),
                2 => ReversePaymentAsync(shopkeeper, p1, "Wrong amount"),
                _ => TestApi.RecordSaleAsync(shopkeeper, customer, (rice, 1m))
            });

            AssertOnly(responses, HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.Conflict, HttpStatusCode.BadRequest);
            Assert.True(await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Payments WHERE Id = {p1} AND ReversedAt IS NOT NULL") <= 1);
            Assert.True(await Db.ScalarAsync<int>($"SELECT CorrectionCount FROM CreditSales WHERE Id = {s2}") <= 1);
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT CorrectionCount FROM CreditSales WHERE Id = {s1}"));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task A_failed_correction_leaves_no_partial_changes()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
            int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
            int oil = await TestApi.CreateProductAsync(shopkeeper, 200m, "LITRE");
            int sale = await SaleAsync(shopkeeper, customer, (rice, 10m));
            Factory.Hooks.FailWhen = db => db.ChangeTracker.Entries<AuditLog>()
                .Any(e => e.State == EntityState.Added && e.Entity.Action == "CreditSale.Corrected");

            HttpResponseMessage response = await CorrectSaleAsync(shopkeeper, sale, 0, "Replace with oil", (oil, 2m, null));
            Factory.Hooks.Reset();

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Equal(1000m, await Db.ScalarAsync<decimal>($"SELECT TotalAmount FROM CreditSales WHERE Id = {sale}"));
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditSaleItems WHERE CreditSaleId = {sale} AND ProductId = {rice}"));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditSaleItems WHERE CreditSaleId = {sale} AND ProductId = {oil}"));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditSaleCorrections WHERE CreditSaleId = {sale}"));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Notifications WHERE CreditSaleId = {sale} AND Type = 'SaleCorrected'"));
            Assert.Equal(1000m, await OutstandingAsync(customer));

            Assert.Equal(HttpStatusCode.OK, (await CorrectSaleAsync(shopkeeper, sale, 0, "Replace with oil", (oil, 2m, null))).StatusCode);
            Assert.Equal(400m, await OutstandingAsync(customer));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task A_failed_reversal_leaves_no_partial_changes()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
            int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
            int s1 = await SaleAsync(shopkeeper, customer, (product, 1m));
            int s2 = await SaleAsync(shopkeeper, customer, (product, 1m));
            int payment = await PaymentAsync(shopkeeper, customer, 150m);
            Factory.Hooks.FailWhen = db => db.ChangeTracker.Entries<Notification>()
                .Any(e => e.State == EntityState.Added && e.Entity.Type == NotificationType.PaymentReversed);

            HttpResponseMessage response = await ReversePaymentAsync(shopkeeper, payment, "Wrong amount");
            Factory.Hooks.Reset();

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Payments WHERE Id = {payment} AND ReversedAt IS NOT NULL"));
            Assert.Equal(150m, await Db.ScalarAsync<decimal>($"SELECT SUM(PaidAmount) FROM CreditSales WHERE Id IN ({s1}, {s2})"));
            Assert.Equal("Paid", await Db.ScalarAsync<string>($"SELECT Status FROM CreditSales WHERE Id = {s1}"));
            Assert.Equal(50m, await OutstandingAsync(customer));
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM AuditLogs WHERE Action = 'Payment.Reversed' AND EntityId = '{payment}'"));

            Assert.Equal(HttpStatusCode.OK, (await ReversePaymentAsync(shopkeeper, payment, "Wrong amount")).StatusCode);
            Assert.Equal(200m, await OutstandingAsync(customer));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task The_database_enforces_complete_reversals_valid_corrections_and_notification_uniqueness()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 10000m);
            int rice = await TestApi.CreateProductAsync(shopkeeper, 100m);
            int sale = await SaleAsync(shopkeeper, customer, (rice, 2m));
            int payment = await PaymentAsync(shopkeeper, customer, 50m);
            int userId = await Db.ScalarAsync<int>("SELECT TOP 1 Id FROM AspNetUsers ORDER BY Id");

            // Payments: a reversal is all three fields or none.
            await Db.AssertRejectedAsync($"UPDATE Payments SET ReversedAt = SYSUTCDATETIME() WHERE Id = {payment}", "CK_Payments_Reversal");
            await Db.AssertRejectedAsync($"UPDATE Payments SET ReversedAt = SYSUTCDATETIME(), ReversedByUserId = {userId}, ReversalReason = '' WHERE Id = {payment}", "CK_Payments_Reversal");
            await Db.AssertAcceptedAsync($"UPDATE Payments SET ReversedAt = SYSUTCDATETIME(), ReversedByUserId = {userId}, ReversalReason = 'x' WHERE Id = {payment}");
            await Db.AssertRejectedAsync("UPDATE CreditSales SET CorrectionCount = -1 WHERE Id = " + sale, "CK_CreditSales_CorrectionCount");

            // Corrections: valid totals, paid amount within the new total, JSON snapshots, the sale's own customer.
            string columns = "INSERT INTO CreditSaleCorrections (CreditSaleId, CustomerId, Reason, PreviousTotal, NewTotal, PaidAmount, PreviousItems, NewItems, CorrectedByUserId, CorrectedAt)";
            await Db.AssertRejectedAsync($"{columns} VALUES ({sale}, {customer}, '', 200, 100, 0, '[]', '[]', {userId}, SYSUTCDATETIME())", "CK_CreditSaleCorrections_Reason");
            await Db.AssertRejectedAsync($"{columns} VALUES ({sale}, {customer}, 'x', 200, 100, 150, '[]', '[]', {userId}, SYSUTCDATETIME())", "CK_CreditSaleCorrections_PaidAmount");
            await Db.AssertRejectedAsync($"{columns} VALUES ({sale}, {customer}, 'x', 200, 0, 0, '[]', '[]', {userId}, SYSUTCDATETIME())", "CK_CreditSaleCorrections_Totals");
            await Db.AssertRejectedAsync($"{columns} VALUES ({sale}, {customer}, 'x', 200, 100, 0, 'not json', '[]', {userId}, SYSUTCDATETIME())", "CK_CreditSaleCorrections_PreviousItems");
            await Db.AssertRejectedAsync($"{columns} VALUES ({sale}, {customer + 100000}, 'x', 200, 100, 0, '[]', '[]', {userId}, SYSUTCDATETIME())", "FK_CreditSaleCorrections_CreditSales");
            await Db.AssertAcceptedAsync($"{columns} VALUES ({sale}, {customer}, 'x', 200, 100, 50, '[]', '[]', {userId}, SYSUTCDATETIME())");

            // Notifications: one PaymentReversed per payment, several SaleCorrected per sale, reminders stay unique.
            string notify = "INSERT INTO Notifications (CustomerId, Type, CreditSaleId, PaymentId, Message, IsRead, ReadAt, CreatedAt) VALUES";
            await Db.AssertAcceptedAsync(
                $"{notify} ({customer}, 'SaleCorrected', {sale}, NULL, 'a', 0, NULL, SYSUTCDATETIME()); {notify} ({customer}, 'SaleCorrected', {sale}, NULL, 'b', 0, NULL, SYSUTCDATETIME())");
            await Db.AssertRejectedAsync(
                $"{notify} ({customer}, 'PaymentReversed', NULL, {payment}, 'a', 0, NULL, SYSUTCDATETIME()); {notify} ({customer}, 'PaymentReversed', NULL, {payment}, 'b', 0, NULL, SYSUTCDATETIME())",
                "UX_Notifications_PaymentId_Type");
            await Db.AssertRejectedAsync(
                $"{notify} ({customer}, 'DueSoon', {sale}, NULL, 'a', 0, NULL, SYSUTCDATETIME()); {notify} ({customer}, 'DueSoon', {sale}, NULL, 'b', 0, NULL, SYSUTCDATETIME())",
                "UX_Notifications_CreditSaleId_Type");
            await Db.AssertRejectedAsync($"{notify} ({customer}, 'PaymentReversed', {sale}, NULL, 'a', 0, NULL, SYSUTCDATETIME())", "CK_Notifications_Reference");
            await Db.AssertRejectedAsync($"{notify} ({customer}, 'SaleCorrected', NULL, {payment}, 'a', 0, NULL, SYSUTCDATETIME())", "CK_Notifications_Reference");

            await Db.AssertReconciledAsync();
        }
    }
}
