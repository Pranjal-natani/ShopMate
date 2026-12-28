using ShopMate.Business.Auth;

namespace ShopMate.Tests.Integration.SqlServer;

/// <summary>
/// The database itself rejects invalid financial data, even when it is written directly in SQL (bypassing the
/// application). Every probe runs in a transaction that is rolled back.
/// </summary>
public sealed class SqlServerConstraintTests(SqlServerFixture fixture) : SqlServerTestBase(fixture)
{
    [SqlServerFact]
    public async Task Schema_is_fully_migrated_and_matches_the_model()
    {
        string[] applied = (await Db.ScalarAsync<string>(
            "SELECT STRING_AGG(CAST(MigrationId AS nvarchar(max)), ',') WITHIN GROUP (ORDER BY MigrationId) FROM __EFMigrationsHistory")).Split(',');

        Assert.Equal(
            ["20261220143209_InitialCreate", "20261220163841_AddIdempotencyKeys", "20261220170619_RequireIdempotencyKeys",
             "20261220174346_AddCreditLimitHistory", "20261220182307_HardenConstraints", "20261220191805_AddInitialShopkeeper",
             "20261221093330_RequireCustomerLoginAndPasswordChange", "20261227141938_AddSaleCorrectionsAndPaymentReversals"],
            applied);
        Assert.Equal("Latin1_General_100_BIN2", await Db.ScalarAsync<string>(
            "SELECT collation_name FROM sys.columns WHERE object_id = OBJECT_ID('dbo.CreditSales') AND name = 'IdempotencyKey'"));
        Assert.Equal("Latin1_General_100_BIN2", await Db.ScalarAsync<string>(
            "SELECT collation_name FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Payments') AND name = 'IdempotencyKey'"));
        // Every ShopMate foreign key keeps history: none cascades deletes.
        Assert.Equal(0, await Db.ScalarAsync<int>(
            "SELECT COUNT(*) FROM sys.foreign_keys WHERE delete_referential_action <> 0 AND OBJECT_NAME(parent_object_id) NOT LIKE 'AspNet%'"));
    }

    [SqlServerFact]
    public async Task Check_unique_and_foreign_key_constraints_reject_invalid_rows()
    {
        (HttpClient shopkeeper, TestUser user) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customerA = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
            int customerB = await TestApi.CreateCustomerAsync(shopkeeper, 5000m);
            int kg = await TestApi.CreateProductAsync(shopkeeper, 10.01m, "KG");
            int piece = await TestApi.CreateProductAsync(shopkeeper, 30m, "PIECE");
            int saleA = await SaleAsync(shopkeeper, customerA, (kg, 1.5m), (piece, 2m)); // partially paid below
            int saleA2 = await SaleAsync(shopkeeper, customerA, (piece, 1m));           // stays unpaid
            int saleB = await SaleAsync(shopkeeper, customerB, (piece, 1m));
            int paymentA = await PaymentAsync(shopkeeper, customerA, 10m);
            int kgItem = await Db.ScalarAsync<int>($"SELECT Id FROM CreditSaleItems WHERE CreditSaleId = {saleA} AND ProductId = {kg}");
            int u = user.Id;

            (string Sql, string[] Constraints)[] probes =
            [
                ($"UPDATE CreditSales SET DueDate = DATEADD(day, 8, SaleDate) WHERE Id = {saleA}", ["CK_CreditSales_DueDate"]),
                ($"UPDATE CreditSales SET TotalAmount = 0 WHERE Id = {saleA2}", ["CK_CreditSales_TotalAmount"]),
                ($"UPDATE CreditSales SET PaidAmount = TotalAmount + 1 WHERE Id = {saleA}", ["CK_CreditSales_PaidAmount", "CK_CreditSales_Status"]),
                ($"UPDATE CreditSales SET Status = 'Paid' WHERE Id = {saleA2}", ["CK_CreditSales_Status"]),
                ($"UPDATE CreditSales SET Status = 'Unpaid' WHERE Id = {saleA}", ["CK_CreditSales_Status"]),
                ($"UPDATE CreditSales SET IdempotencyKey = NULL WHERE Id = {saleA}", ["IdempotencyKey"]),
                ($"UPDATE CreditSales SET IdempotencyKey = '' WHERE Id = {saleA}", ["CK_CreditSales_Idempotency"]),
                ($"UPDATE CreditSales SET IdempotencyRequestHash = 'abc' WHERE Id = {saleA}", ["CK_CreditSales_Idempotency"]),
                ($"UPDATE CreditSales SET IdempotencyKey = (SELECT IdempotencyKey FROM CreditSales WHERE Id = {saleA}) WHERE Id = {saleA2}", ["UX_CreditSales_IdempotencyKey"]),
                ($"UPDATE CreditSales SET CustomerId = {customerB} WHERE Id = {saleA}", ["FK_PaymentAllocations_CreditSales", "FK_Notifications_CreditSales", "REFERENCE"]),
                ($"UPDATE CreditSaleItems SET LineTotal = LineTotal + 0.01 WHERE Id = {kgItem}", ["CK_CreditSaleItems_LineTotal"]),
                ($"UPDATE CreditSaleItems SET Unit = 'Piece' WHERE Id = {kgItem}", ["CK_CreditSaleItems_WholeUnits"]),
                ($"UPDATE CreditSaleItems SET Unit = 'Dozen' WHERE Id = {kgItem}", ["CK_CreditSaleItems_Unit"]),
                ($"UPDATE CreditSaleItems SET Quantity = 0, LineTotal = 0 WHERE Id = {kgItem}", ["CK_CreditSaleItems_Quantity"]),
                ($"UPDATE CreditSaleItems SET UnitPrice = 0, LineTotal = 0 WHERE Id = {kgItem}", ["CK_CreditSaleItems_UnitPrice"]),
                ($"INSERT INTO CreditSaleItems (CreditSaleId, ProductId, ProductName, Unit, UnitPrice, Quantity, LineTotal) SELECT CreditSaleId, ProductId, ProductName, Unit, UnitPrice, Quantity, LineTotal FROM CreditSaleItems WHERE Id = {kgItem}", ["UX_CreditSaleItems_CreditSaleId_ProductId"]),
                ($"UPDATE Customers SET Status = 'Deleted' WHERE Id = {customerA}", ["CK_Customers_Status"]),
                ($"UPDATE Customers SET OutstandingBalance = -1 WHERE Id = {customerA}", ["CK_Customers_OutstandingBalance"]),
                ($"UPDATE Customers SET CreditLimit = -1 WHERE Id = {customerA}", ["CK_Customers_CreditLimit"]),
                ($"DELETE FROM Customers WHERE Id = {customerA}", ["REFERENCE constraint"]),
                ($"UPDATE Products SET Unit = 'Box' WHERE Id = {kg}", ["CK_Products_Unit"]),
                ($"UPDATE Products SET SellingPrice = 0 WHERE Id = {kg}", ["CK_Products_SellingPrice"]),
                ($"UPDATE Products SET Name = (SELECT Name FROM Products WHERE Id = {piece}) WHERE Id = {kg}", ["UX_Products_Name_Active"]),
                ($"DELETE FROM Products WHERE Id = {kg}", ["REFERENCE constraint"]),
                ($"UPDATE Payments SET Method = 'Card' WHERE Id = {paymentA}", ["CK_Payments_Method"]),
                ($"UPDATE Payments SET Amount = 0 WHERE Id = {paymentA}", ["CK_Payments_Amount"]),
                ($"UPDATE Payments SET IdempotencyKey = '' WHERE Id = {paymentA}", ["CK_Payments_Idempotency"]),
                ($"INSERT INTO Payments (CustomerId, Amount, Method, PaymentDate, CreatedAt, RecordedByUserId, IdempotencyKey, IdempotencyRequestHash) SELECT CustomerId, Amount, Method, PaymentDate, CreatedAt, RecordedByUserId, IdempotencyKey, IdempotencyRequestHash FROM Payments WHERE Id = {paymentA}", ["UX_Payments_IdempotencyKey"]),
                ($"INSERT INTO PaymentAllocations (PaymentId, CreditSaleId, CustomerId, Amount) VALUES ({paymentA}, {saleB}, {customerA}, 1)", ["FK_PaymentAllocations_CreditSales"]),
                ($"INSERT INTO PaymentAllocations (PaymentId, CreditSaleId, CustomerId, Amount) VALUES ({paymentA}, {saleB}, {customerB}, 1)", ["FK_PaymentAllocations_Payments"]),
                ($"INSERT INTO PaymentAllocations (PaymentId, CreditSaleId, CustomerId, Amount) VALUES ({paymentA}, {saleA2}, {customerA}, 0)", ["CK_PaymentAllocations_Amount"]),
                ($"INSERT INTO PaymentAllocations (PaymentId, CreditSaleId, CustomerId, Amount) VALUES ({paymentA}, {saleA}, {customerA}, 1)", ["UX_PaymentAllocations_PaymentId_CustomerId_CreditSaleId"]),
                ($"INSERT INTO Notifications (CustomerId, Type, CreditSaleId, PaymentId, Message, IsRead, ReadAt, CreatedAt) VALUES ({customerB}, 'DueSoon', {saleA}, NULL, 'x', 0, NULL, SYSUTCDATETIME())", ["FK_Notifications_CreditSales"]),
                ($"INSERT INTO Notifications (CustomerId, Type, CreditSaleId, PaymentId, Message, IsRead, ReadAt, CreatedAt) VALUES ({customerB}, 'PaymentRecorded', NULL, {paymentA}, 'x', 0, NULL, SYSUTCDATETIME())", ["FK_Notifications_Payments", "UX_Notifications_PaymentId"]),
                ($"INSERT INTO Notifications (CustomerId, Type, CreditSaleId, PaymentId, Message, IsRead, ReadAt, CreatedAt) VALUES ({customerA}, 'SaleRecorded', {saleA}, NULL, 'x', 0, NULL, SYSUTCDATETIME())", ["UX_Notifications_CreditSaleId_Type"]),
                ($"INSERT INTO Notifications (CustomerId, Type, CreditSaleId, PaymentId, Message, IsRead, ReadAt, CreatedAt) VALUES ({customerA}, 'PaymentRecorded', {saleA}, NULL, 'x', 0, NULL, SYSUTCDATETIME())", ["CK_Notifications_Reference"]),
                ($"UPDATE Notifications SET IsRead = 1, ReadAt = NULL WHERE CustomerId = {customerA}", ["CK_Notifications_ReadAt"]),
                ($"INSERT INTO CreditLimitHistory (CustomerId, PreviousCreditLimit, NewCreditLimit, ChangedByUserId, ChangedAt) VALUES ({customerA}, NULL, 100, {u}, SYSUTCDATETIME())", ["UX_CreditLimitHistory_CustomerId_FirstAssignment"]),
                ($"INSERT INTO CreditLimitHistory (CustomerId, PreviousCreditLimit, NewCreditLimit, ChangedByUserId, ChangedAt) VALUES ({customerA}, 100, 100, {u}, SYSUTCDATETIME())", ["CK_CreditLimitHistory_Changed"]),
                ($"INSERT INTO CreditLimitHistory (CustomerId, PreviousCreditLimit, NewCreditLimit, ChangedByUserId, ChangedAt) VALUES ({customerA}, 100, -1, {u}, SYSUTCDATETIME())", ["CK_CreditLimitHistory_NewCreditLimit"]),
                ($"INSERT INTO CreditLimitHistory (CustomerId, PreviousCreditLimit, NewCreditLimit, ChangedByUserId, ChangedAt) VALUES (-1, 100, 200, {u}, SYSUTCDATETIME())", ["FK_CreditLimitHistory_Customers"]),
                ($"INSERT INTO Shops (Name, SingletonKey, CreatedAt, CreatedByUserId) VALUES ('Second', 2, SYSUTCDATETIME(), {u})", ["CK_Shops_SingletonKey"]),
                ($"INSERT INTO Shops (Name, SingletonKey, CreatedAt, CreatedByUserId) VALUES ('One', 1, SYSUTCDATETIME(), {u}), ('Two', 1, SYSUTCDATETIME(), {u})", ["UX_Shops_SingletonKey"]),
                ("UPDATE Shops SET ShopkeeperUserId = -1", ["FK_Shops_AspNetUsers_ShopkeeperUserId"]),
                // A customer cannot exist without a login, and one login cannot belong to two customers.
                ($"INSERT INTO Customers (Name, Phone, CreditLimit, OutstandingBalance, Status, UserId, CreatedAt, CreatedByUserId) VALUES ('No Login', '9876543210', 0, 0, 'Active', NULL, SYSUTCDATETIME(), {u})", ["Cannot insert the value NULL into column 'UserId'"]),
                ($"INSERT INTO Customers (Name, Phone, CreditLimit, OutstandingBalance, Status, UserId, CreatedAt, CreatedByUserId) SELECT 'Shared Login', Phone, 0, 0, 'Active', UserId, SYSUTCDATETIME(), {u} FROM Customers WHERE Id = {customerA}", ["UX_Customers_UserId"]),
                // Every customer has a login: the login of a registered customer cannot be removed.
                ($"DELETE FROM AspNetUsers WHERE Id = (SELECT UserId FROM Customers WHERE Id = {customerA})", ["REFERENCE constraint"])
            ];

            foreach ((string sql, string[] constraints) in probes)
            {
                await Db.AssertRejectedAsync(sql, constraints);
            }

            // Keys differ only in case: distinct keys under the binary collation (the application compares exactly).
            await Db.AssertAcceptedAsync($"UPDATE CreditSales SET IdempotencyKey = UPPER((SELECT IdempotencyKey FROM CreditSales WHERE Id = {saleA})) WHERE Id = {saleA2}");
            // Valid direct changes still pass (the probes are not rejecting everything).
            await Db.AssertAcceptedAsync($"UPDATE Customers SET Status = 'Blocked' WHERE Id = {customerA}");

            // Nothing from the probes was kept.
            await Db.AssertReconciledAsync();
            Assert.Equal(0, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM Customers WHERE Id = {customerA} AND Status <> 'Active'"));
        }
    }

    [SqlServerFact]
    public async Task Database_rounds_line_totals_exactly_like_the_application()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            int customer = await TestApi.CreateCustomerAsync(shopkeeper, 100000m);
            (decimal Price, decimal Quantity, decimal Expected)[] cases =
            [
                (2.25m, 0.5m, 1.13m),       // 1.125: half away from zero (banker's rounding would give 1.12)
                (0.05m, 0.1m, 0.01m),       // 0.005
                (33.33m, 1.5m, 50.00m),     // 49.995
                (10.01m, 0.125m, 1.25m),    // 1.25125
                (99.99m, 2.345m, 234.48m),  // 234.47655
                (7.77m, 0.333m, 2.59m)      // 2.58741
            ];

            List<(int ProductId, decimal Quantity)> items = [];
            foreach ((decimal price, decimal quantity, _) in cases)
            {
                items.Add((await TestApi.CreateProductAsync(shopkeeper, price, "KG"), quantity));
            }

            int sale = await SaleAsync(shopkeeper, customer, [.. items]);

            for (int i = 0; i < cases.Length; i++)
            {
                (decimal price, decimal quantity, decimal expected) = cases[i];
                decimal stored = await Db.ScalarAsync<decimal>($"SELECT LineTotal FROM CreditSaleItems WHERE CreditSaleId = {sale} AND ProductId = {items[i].ProductId}");
                decimal sqlRound = await Db.ScalarAsync<decimal>(
                    $"SELECT ROUND(CAST({quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)} AS decimal(18,3)) * CAST({price.ToString(System.Globalization.CultureInfo.InvariantCulture)} AS decimal(18,2)), 2)");

                Assert.Equal(expected, Math.Round(quantity * price, 2, MidpointRounding.AwayFromZero));
                Assert.Equal(expected, stored);
                Assert.Equal(expected, sqlRound);
            }

            Assert.Equal(cases.Sum(c => c.Expected), await Db.ScalarAsync<decimal>($"SELECT TotalAmount FROM CreditSales WHERE Id = {sale}"));
            Assert.Equal(1, await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM CreditSales WHERE Id = {sale} AND DueDate = DATEADD(day, 7, SaleDate)"));
            await Db.AssertReconciledAsync();
        }
    }

    [SqlServerFact]
    public async Task Staff_role_and_customer_isolation_hold_on_sql_server()
    {
        (HttpClient shopkeeper, _) = await ShopkeeperAsync();
        using (shopkeeper)
        {
            (int ownId, HttpClient customer) = await TestApi.CreateCustomerWithLoginAsync(Factory, shopkeeper);
            int otherId = await TestApi.CreateCustomerAsync(shopkeeper);
            int product = await TestApi.CreateProductAsync(shopkeeper, 10m, "PIECE");
            int otherSale = await SaleAsync(shopkeeper, otherId, (product, 1m));
            using HttpClient staff = await Factory.CreateClientAsAsync(UserRoles.Staff);

            using (customer)
            {
                Assert.Equal(System.Net.HttpStatusCode.OK, (await customer.GetAsync($"/api/customers/{ownId}/ledger")).StatusCode);
                Assert.Equal(System.Net.HttpStatusCode.NotFound, (await customer.GetAsync($"/api/customers/{otherId}/ledger")).StatusCode);
                Assert.Equal(System.Net.HttpStatusCode.NotFound, (await customer.GetAsync($"/api/sales/{otherSale}")).StatusCode);
                Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await customer.GetAsync("/api/reports/summary")).StatusCode);
            }

            Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await staff.GetAsync($"/api/customers/{otherId}/ledger")).StatusCode);
            Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await TestApi.RecordPaymentAsync(staff, otherId, 1m)).StatusCode);
        }
    }
}
