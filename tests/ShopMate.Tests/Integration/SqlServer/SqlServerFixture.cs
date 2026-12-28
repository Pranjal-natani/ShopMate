using System.Globalization;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Data.Database;

namespace ShopMate.Tests.Integration.SqlServer;

/// <summary>
/// Runs only when the environment variable SHOPMATE_SQLSERVER_TESTS holds a connection string to the temporary
/// ShopMateDb_Test database, for example:
/// Server=localhost;Database=ShopMateDb_Test;Trusted_Connection=True;TrustServerCertificate=True
/// Otherwise the test is reported as skipped, so `dotnet test` works without SQL Server.
/// </summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(SqlServerFixture.ConnectionString))
        {
            Skip = $"Set {SqlServerFixture.EnvironmentVariable} to a {SqlServerFixture.AllowedDatabase} connection string to run SQL Server tests.";
        }
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server (ShopMateDb_Test)";
}

/// <summary>
/// One real SQL Server host for all SQL Server tests, on a temporary database of its own. Safety rules:
/// <list type="bullet">
/// <item>Only the database name ShopMateDb_Test is accepted (never ShopMateDb, ShopMateDb_Dev or any other database).</item>
/// <item>The database is created from the project's migrations when the tests start (an aborted earlier run's
/// ShopMateDb_Test is dropped first) and dropped again when they finish, also after failures.</item>
/// <item>Nothing else on the server is read or changed.</item>
/// </list>
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string EnvironmentVariable = "SHOPMATE_SQLSERVER_TESTS";
    public const string AllowedDatabase = "ShopMateDb_Test";

    private static readonly string[] Tables =
    [
        "Notifications", "PaymentAllocations", "Payments", "CreditSaleCorrections", "CreditSaleItems", "CreditSales",
        "CreditLimitHistory", "AuditLogs", "Shops", "Customers", "Products", "AspNetUsers"
    ];

    private bool _created;

    public static string? ConnectionString => Environment.GetEnvironmentVariable(EnvironmentVariable);

    public SqlServerApiFactory Factory { get; private set; } = null!;

    public string BaselineCounts { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            return; // every test is skipped
        }

        SqlConnectionStringBuilder builder = new(ConnectionString);
        if (!string.Equals(builder.InitialCatalog, AllowedDatabase, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"SQL Server tests run only against the temporary {AllowedDatabase} database; the connection string points to '{builder.InitialCatalog}'.");
        }

        // A dedicated, disposable database: anything left by an aborted run is discarded, then the schema is built
        // from the migrations exactly as a new deployment would be.
        await DropTestDatabaseAsync();
        DbContextOptions<ShopMateDbContext> options = new DbContextOptionsBuilder<ShopMateDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;
        await using (ShopMateDbContext migrator = new(options))
        {
            await migrator.Database.MigrateAsync();
        }

        _created = true;
        Factory = new SqlServerApiFactory(ConnectionString);

        // Starts the host (role and Admin bootstrap) and checks the schema is current.
        using IServiceScope scope = Factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        string[] pending = (await db.Database.GetPendingMigrationsAsync()).ToArray();
        if (pending.Length > 0)
        {
            throw new InvalidOperationException($"{AllowedDatabase} has pending migrations: {string.Join(", ", pending)}.");
        }

        BaselineCounts = await CountsAsync();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString) || !_created)
        {
            return;
        }

        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        await DropTestDatabaseAsync();
    }

    /// <summary>Drops ShopMateDb_Test (and only that database) if it exists.</summary>
    private static async Task DropTestDatabaseAsync()
    {
        SqlConnectionStringBuilder master = new(ConnectionString) { InitialCatalog = "master" };
        SqlConnection.ClearAllPools();
        await using SqlConnection connection = new(master.ConnectionString);
        await connection.OpenAsync();
        // The name is a constant, never taken from configuration.
        await using SqlCommand command = new(
            $"IF DB_ID(N'{AllowedDatabase}') IS NOT NULL BEGIN " +
            $"ALTER DATABASE [{AllowedDatabase}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{AllowedDatabase}]; END",
            connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<T> ScalarAsync<T>(string sql)
    {
        await using SqlConnection connection = new(ConnectionString);
        await connection.OpenAsync();
        await using SqlCommand command = new(sql, connection);
        object? value = await command.ExecuteScalarAsync();
        return (T)Convert.ChangeType(value!, typeof(T), CultureInfo.InvariantCulture);
    }

    public async Task ExecuteAsync(string sql)
    {
        await using SqlConnection connection = new(ConnectionString);
        await connection.OpenAsync();
        await using SqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Runs <paramref name="sql"/> in a transaction that is always rolled back and asserts that SQL Server rejects it
    /// because of <paramref name="constraint"/> (CHECK, FOREIGN KEY, UNIQUE or NOT NULL).
    /// </summary>
    public async Task AssertRejectedAsync(string sql, params string[] constraints)
    {
        SqlException error = await Assert.ThrowsAsync<SqlException>(() => InRolledBackTransactionAsync(sql));
        Assert.True(constraints.Any(c => error.Message.Contains(c, StringComparison.OrdinalIgnoreCase)),
            $"Expected a violation of {string.Join(" or ", constraints)} for [{sql}], got: {error.Message}");
    }

    /// <summary>Runs <paramref name="sql"/> in a transaction that is always rolled back; it must succeed.</summary>
    public Task AssertAcceptedAsync(string sql)
    {
        return InRolledBackTransactionAsync(sql);
    }

    /// <summary>
    /// Financial reconciliation over the whole database. Returns a description of every mismatch (empty = consistent).
    /// </summary>
    public async Task<string> ReconcileAsync()
    {
        string[] checks =
        [
            "Customer.OutstandingBalance <> sum of sale balances|SELECT COUNT(*) FROM Customers c WHERE c.OutstandingBalance <> ISNULL((SELECT SUM(s.TotalAmount - s.PaidAmount) FROM CreditSales s WHERE s.CustomerId = c.Id), 0)",
            "CreditSale.PaidAmount <> sum of valid allocations|SELECT COUNT(*) FROM CreditSales s WHERE s.PaidAmount <> ISNULL((SELECT SUM(a.Amount) FROM PaymentAllocations a JOIN Payments p ON p.Id = a.PaymentId WHERE a.CreditSaleId = s.Id AND p.ReversedAt IS NULL), 0)",
            "CreditSale.CorrectionCount <> number of corrections|SELECT COUNT(*) FROM CreditSales s WHERE s.CorrectionCount <> (SELECT COUNT(*) FROM CreditSaleCorrections c WHERE c.CreditSaleId = s.Id)",
            "Latest correction total <> sale total|SELECT COUNT(*) FROM CreditSales s WHERE EXISTS (SELECT 1 FROM CreditSaleCorrections c WHERE c.CreditSaleId = s.Id) AND s.TotalAmount <> (SELECT TOP 1 c.NewTotal FROM CreditSaleCorrections c WHERE c.CreditSaleId = s.Id ORDER BY c.Id DESC)",
            "Payment.Amount <> sum of allocations|SELECT COUNT(*) FROM Payments p WHERE p.Amount <> ISNULL((SELECT SUM(a.Amount) FROM PaymentAllocations a WHERE a.PaymentId = p.Id), 0)",
            "CreditSale.TotalAmount <> sum of line totals|SELECT COUNT(*) FROM CreditSales s WHERE s.TotalAmount <> ISNULL((SELECT SUM(i.LineTotal) FROM CreditSaleItems i WHERE i.CreditSaleId = s.Id), 0)",
            "Allocation across customers|SELECT COUNT(*) FROM PaymentAllocations a JOIN CreditSales s ON s.Id = a.CreditSaleId JOIN Payments p ON p.Id = a.PaymentId WHERE s.CustomerId <> a.CustomerId OR p.CustomerId <> a.CustomerId",
            "Sale status does not match amounts|SELECT COUNT(*) FROM CreditSales WHERE NOT ((Status = 'Unpaid' AND PaidAmount = 0) OR (Status = 'PartiallyPaid' AND PaidAmount > 0 AND PaidAmount < TotalAmount) OR (Status = 'Paid' AND PaidAmount = TotalAmount))",
            "DueDate <> SaleDate + 7|SELECT COUNT(*) FROM CreditSales WHERE DueDate <> DATEADD(day, 7, SaleDate)",
            "Customer without a Customer-role login|SELECT COUNT(*) FROM Customers c WHERE NOT EXISTS (SELECT 1 FROM AspNetUserRoles ur JOIN AspNetRoles r ON r.Id = ur.RoleId WHERE ur.UserId = c.UserId AND r.Name = 'Customer')",
            "Credit limit <> latest history entry|SELECT COUNT(*) FROM Customers c WHERE EXISTS (SELECT 1 FROM CreditLimitHistory h WHERE h.CustomerId = c.Id) AND c.CreditLimit <> (SELECT TOP 1 h.NewCreditLimit FROM CreditLimitHistory h WHERE h.CustomerId = c.Id ORDER BY h.ChangedAt DESC, h.Id DESC)"
        ];

        List<string> mismatches = [];
        foreach (string check in checks)
        {
            string[] parts = check.Split('|');
            int count = await ScalarAsync<int>(parts[1]);
            if (count != 0)
            {
                mismatches.Add($"{parts[0]}: {count}");
            }
        }

        return string.Join("; ", mismatches);
    }

    public async Task AssertReconciledAsync()
    {
        Assert.Equal(string.Empty, await ReconcileAsync());
    }

    private async Task InRolledBackTransactionAsync(string sql)
    {
        await using SqlConnection connection = new(ConnectionString);
        await connection.OpenAsync();
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            await using SqlCommand command = new(sql, connection, transaction);
            await command.ExecuteNonQueryAsync();
        }
        finally
        {
            if (transaction.Connection is not null)
            {
                await transaction.RollbackAsync();
            }
        }
    }

    private async Task<string> CountsAsync()
    {
        List<string> parts = [];
        foreach (string table in Tables)
        {
            parts.Add($"{table}={await ScalarAsync<int>($"SELECT COUNT(*) FROM [{table}]")}");
        }

        return string.Join(" ", parts);
    }
}

/// <summary>The real application pipeline on SQL Server, with save hooks to inject failures and pauses.</summary>
public sealed class SqlServerApiFactory(string connectionString) : ShopMateApiFactory
{
    public SaveHooks Hooks { get; } = new();

    protected override string? SqlServerConnectionString => connectionString;

    protected override void ConfigureDbContext(DbContextOptionsBuilder options)
    {
        options.AddInterceptors(new SaveHookInterceptor(Hooks));
    }

    private sealed class SaveHookInterceptor(SaveHooks hooks) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            DbContext context = eventData.Context!;
            if (hooks.FailWhen is { } fail && fail(context))
            {
                throw new InvalidOperationException("Simulated database failure (test hook).");
            }

            if (hooks.PauseWhen is { } pause && pause(context))
            {
                hooks.PauseWhen = null; // pause only the first matching save
                hooks.Reached.TrySetResult();
                await hooks.Release.Task.WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);
            }

            return result;
        }
    }
}

/// <summary>Test hooks applied to every SaveChanges of the SQL Server host. Reset by every test that uses them.</summary>
public sealed class SaveHooks
{
    /// <summary>Throws before saving when this returns true (the surrounding transaction rolls back).</summary>
    public Func<DbContext, bool>? FailWhen { get; set; }

    /// <summary>Holds the first matching save (its transaction stays open) until <see cref="Release"/> completes.</summary>
    public Func<DbContext, bool>? PauseWhen { get; set; }

    public TaskCompletionSource Reached { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Release { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Reset()
    {
        FailWhen = null;
        PauseWhen = null;
        Release.TrySetResult();
        Reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
