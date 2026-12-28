using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Notifications;
using ShopMate.Business.Time;
using ShopMate.Data.Database;
using ShopMate.Data.Identity;
using ShopMate.Data.Security;

namespace ShopMate.Tests.Integration;

/// <summary>
/// Hosts the real ShopMate.Server pipeline in memory. By default SQL Server is replaced by an EF Core in-memory
/// database (one per factory instance), so these tests never touch ShopMateDb, ShopMateDb_Dev or any SQL Server database.
/// The opt-in SQL Server tests (Integration/SqlServer) override <see cref="SqlServerConnectionString"/>.
/// All settings are test-only values.
/// </summary>
public class ShopMateApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@shopmate.test";
    public const string AdminPassword = "AdminPass123";
    public const string SigningKey = "test-only-signing-key-0123456789-abcdefghijklmnop";
    public const string Issuer = "ShopMate";
    public const string Audience = "ShopMate.Api";

    private readonly string _databaseName = "ShopMateTests_" + Guid.NewGuid().ToString("N");

    /// <summary>
    /// Drives the shop calendar (sale dates, due dates, overdue checks). Token lifetimes keep using real time.
    /// </summary>
    public TestClock Clock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", SqlServerConnectionString ?? "Server=not-used-by-tests;Database=not-used");
        builder.UseSetting("Jwt:Issuer", Issuer);
        builder.UseSetting("Jwt:Audience", Audience);
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("AdminBootstrap:Email", AdminEmail);
        builder.UseSetting("AdminBootstrap:Password", AdminPassword);
        // Tests run the due-date job explicitly instead of on a timer.
        builder.UseSetting("Notifications:BackgroundEnabled", "false");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ShopClock>();
            services.AddSingleton(new ShopClock(Clock, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")));

            if (SqlServerConnectionString is not null)
            {
                // Real SQL Server: keep the application's registration and only add test hooks (interceptors).
                services.ConfigureDbContext<ShopMateDbContext>(ConfigureDbContext);
                return;
            }

            // Replace the SQL Server registration with the in-memory provider.
            services.RemoveAll<DbContextOptions<ShopMateDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<ShopMateDbContext>>();
            services.AddDbContext<ShopMateDbContext>(options =>
            {
                options
                    .UseInMemoryDatabase(_databaseName)
                    // The in-memory provider has no transactions; the code under test still opens them.
                    .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning));
                ConfigureDbContext(options);
            });
        });
    }

    /// <summary>
    /// Null (default): the EF Core in-memory provider. Otherwise the real SQL Server database to run against
    /// (see <see cref="SqlServer.SqlServerFixture"/>, which only allows the temporary ShopMateDb_Test).
    /// </summary>
    protected virtual string? SqlServerConnectionString => null;

    /// <summary>Lets a derived factory add, for example, a failure-injecting interceptor.</summary>
    protected virtual void ConfigureDbContext(DbContextOptionsBuilder options)
    {
    }

    /// <summary>
    /// True (default): the shop is initialized when the host starts (written directly, as the Admin would have done),
    /// because almost every test exercises normal shop operations. The setup-sequence tests use false.
    /// The initial Shopkeeper is not created, so those tests can create it through the API.
    /// </summary>
    protected virtual bool InitializeShopOnStartup => true;

    protected override IHost CreateHost(IHostBuilder builder)
    {
        IHost host = base.CreateHost(builder);
        if (InitializeShopOnStartup)
        {
            using IServiceScope scope = host.Services.CreateScope();
            ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
            if (!db.Shops.Any())
            {
                int adminId = db.Users.Where(u => u.Email == AdminEmail).Select(u => u.Id).Single();
                db.Shops.Add(new Shop { Name = "Test Shop", CreatedAt = DateTime.UtcNow, CreatedByUserId = adminId });
                db.SaveChanges();
            }
        }

        return host;
    }

    /// <summary>Runs the scheduled due-date check once, as the background service would.</summary>
    public async Task<DueDateCheckResult> RunDueDateCheckAsync()
    {
        using IServiceScope scope = Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<DueDateNotificationService>().RunAsync(CancellationToken.None);
    }

    /// <summary>
    /// Verifies the financial invariants directly in the database:
    /// Customer.OutstandingBalance = sum of its sales' balances, CreditSale.PaidAmount = sum of its allocations,
    /// Payment.Amount = sum of its allocations, allocations never cross customers, statuses match amounts.
    /// </summary>
    public async Task AssertFinancialConsistencyAsync()
    {
        using IServiceScope scope = Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        List<Customer> customers = await db.Customers.AsNoTracking().ToListAsync();
        List<CreditSale> sales = await db.CreditSales.AsNoTracking().ToListAsync();
        List<Payment> payments = await db.Payments.AsNoTracking().ToListAsync();
        List<PaymentAllocation> allocations = await db.PaymentAllocations.AsNoTracking().ToListAsync();
        List<CreditSaleItem> items = await db.CreditSaleItems.AsNoTracking().ToListAsync();
        List<CreditSaleCorrection> corrections = await db.CreditSaleCorrections.AsNoTracking().ToListAsync();
        HashSet<int> reversed = payments.Where(p => p.IsReversed).Select(p => p.Id).ToHashSet();

        foreach (Customer customer in customers)
        {
            decimal open = sales.Where(s => s.CustomerId == customer.Id).Sum(s => s.TotalAmount - s.PaidAmount);
            Assert.True(customer.OutstandingBalance == open, $"Customer {customer.Id}: outstanding {customer.OutstandingBalance} != open sales {open}");
            Assert.True(customer.OutstandingBalance >= 0);
        }

        foreach (CreditSale sale in sales)
        {
            // Allocations of reversed payments are kept as history but no longer count as paid.
            decimal allocated = allocations.Where(a => a.CreditSaleId == sale.Id && !reversed.Contains(a.PaymentId)).Sum(a => a.Amount);
            Assert.True(sale.PaidAmount == allocated, $"Sale {sale.Id}: paid {sale.PaidAmount} != valid allocations {allocated}");
            List<CreditSaleItem> saleItems = items.Where(i => i.CreditSaleId == sale.Id).ToList();
            if (saleItems.Count > 0)
            {
                Assert.True(sale.TotalAmount == saleItems.Sum(i => i.LineTotal), $"Sale {sale.Id}: total {sale.TotalAmount} != sum of line totals");
            }

            Assert.All(saleItems, i => Assert.Equal(CreditSaleItem.CalculateLineTotal(i.Quantity, i.UnitPrice), i.LineTotal));
            Assert.Equal(corrections.Count(c => c.CreditSaleId == sale.Id), sale.CorrectionCount);
            CreditSaleCorrection? latest = corrections.Where(c => c.CreditSaleId == sale.Id).OrderBy(c => c.Id).LastOrDefault();
            if (latest is not null)
            {
                Assert.Equal(sale.TotalAmount, latest.NewTotal);
            }
            Assert.InRange(sale.PaidAmount, 0m, sale.TotalAmount);
            SaleStatus expected = sale.PaidAmount == 0 ? SaleStatus.Unpaid
                : sale.PaidAmount == sale.TotalAmount ? SaleStatus.Paid : SaleStatus.PartiallyPaid;
            Assert.Equal(expected, sale.Status);
            Assert.Equal(sale.SaleDate.AddDays(7), sale.DueDate);
        }

        foreach (Payment payment in payments)
        {
            decimal allocated = allocations.Where(a => a.PaymentId == payment.Id).Sum(a => a.Amount);
            Assert.True(payment.Amount == allocated, $"Payment {payment.Id}: amount {payment.Amount} != allocations {allocated}");
        }

        foreach (PaymentAllocation allocation in allocations)
        {
            Assert.Equal(payments.Single(p => p.Id == allocation.PaymentId).CustomerId, allocation.CustomerId);
            Assert.Equal(sales.Single(s => s.Id == allocation.CreditSaleId).CustomerId, allocation.CustomerId);
        }
    }

    /// <summary>Creates an account directly (bypassing the API), for example Customer accounts or inactive users.</summary>
    public async Task<TestUser> CreateUserAsync(string role, bool isActive = true)
    {
        using IServiceScope scope = Services.CreateScope();
        UserManager<ApplicationUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        string email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@shopmate.test";
        const string password = "UserPass123";
        ApplicationUser user = new()
        {
            UserName = email,
            Email = email,
            FullName = $"Test {role}",
            IsActive = isActive,
            CreatedAt = DateTime.UtcNow
        };

        AssertSucceeded(await userManager.CreateAsync(user, password));
        AssertSucceeded(await userManager.AddToRoleAsync(user, role));
        return new TestUser(user.Id, email, password);
    }

    public async Task SetActiveAsync(int userId, bool isActive)
    {
        using IServiceScope scope = Services.CreateScope();
        UserManager<ApplicationUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser user = (await userManager.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture)))!;
        user.IsActive = isActive;
        AssertSucceeded(await userManager.UpdateAsync(user));
    }

    public async Task<ApplicationUser> FindUserAsync(string email)
    {
        using IServiceScope scope = Services.CreateScope();
        UserManager<ApplicationUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return (await userManager.FindByEmailAsync(email))!;
    }

    /// <summary>Logs in through the API and returns the access token.</summary>
    public async Task<string> LoginAsync(string email, string password)
    {
        using HttpClient client = CreateClient();
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("accessToken").GetString()!;
    }

    /// <summary>Creates a user with the given role and returns an HTTP client authenticated as that user.</summary>
    public async Task<HttpClient> CreateClientAsAsync(string role)
    {
        TestUser user = await CreateUserAsync(role);
        return CreateClient(await LoginAsync(user.Email, user.Password));
    }

    public HttpClient CreateClient(string? accessToken)
    {
        HttpClient client = CreateClient();
        if (accessToken is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return client;
    }

    /// <summary>
    /// Builds a token for an existing user with valid claims, letting a test change one aspect
    /// (key, issuer, audience, lifetime) to prove the server rejects it.
    /// </summary>
    public async Task<string> CreateCustomTokenAsync(
        string email,
        string? role,
        string? signingKey = null,
        string? issuer = null,
        string? audience = null,
        DateTime? issuedAt = null,
        TimeSpan? lifetime = null)
    {
        ApplicationUser user = await FindUserAsync(email);
        DateTime iat = issuedAt ?? DateTime.UtcNow;

        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = issuer ?? Issuer,
            Audience = audience ?? Audience,
            IssuedAt = iat,
            NotBefore = iat,
            Expires = iat + (lifetime ?? TimeSpan.FromMinutes(60)),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey ?? SigningKey)), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtClaimNames.Subject] = user.Id.ToString(CultureInfo.InvariantCulture),
                [JwtClaimNames.Email] = email,
                [JwtClaimNames.SecurityStampHash] = JwtTokenService.HashSecurityStamp(user.SecurityStamp)
            }
        };
        if (role is not null)
        {
            descriptor.Claims[JwtClaimNames.Role] = role;
        }

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private static void AssertSucceeded(IdentityResult result)
    {
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}

public sealed record TestUser(int Id, string Email, string Password);

/// <summary>A host whose shop has not been initialized yet (tests of the setup sequence).</summary>
public sealed class UninitializedShopApiFactory : ShopMateApiFactory
{
    protected override bool InitializeShopOnStartup => false;
}
