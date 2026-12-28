using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using ShopMate.Business.Auth;
using ShopMate.Business.Persistence;
using ShopMate.Data.Database;
using ShopMate.Data.Identity;
using ShopMate.Business.Reports;
using ShopMate.Data.Reports;
using ShopMate.Data.Repositories;
using ShopMate.Data.Security;

namespace ShopMate.Data;

public static class DependencyInjection
{
    private const string ConnectionStringName = "DefaultConnection";

    public static IServiceCollection AddDataServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is missing. " +
                "Set it in appsettings.Development.json, user-secrets, or the " +
                "ConnectionStrings__DefaultConnection environment variable.");

        services.AddDbContext<ShopMateDbContext>(options =>
            options.UseSqlServer(connectionString));

        // Reports only Healthy or Unhealthy; error details go to the log, not to the caller.
        services.AddHealthChecks()
            .AddDbContextCheck<ShopMateDbContext>(name: "database");

        services.TryAddSingleton(TimeProvider.System);

        AddIdentity(services, configuration);
        AddPersistence(services);

        return services;
    }

    private static void AddIdentity(IServiceCollection services, IConfiguration configuration)
    {
        // Passwords are stored only as hashes (Identity's PasswordHasher: PBKDF2 with HMAC-SHA512).
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                // The user name is always the (already validated) email, so any character valid in an email is allowed,
                // for example an apostrophe, which Identity's default user-name character set rejects.
                options.User.AllowedUserNameCharacters = string.Empty;

                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<ShopMateDbContext>();

        // Startup fails if the JWT settings are missing or the signing key is too short.
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer), "Jwt:Issuer is required.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Audience), "Jwt:Audience is required.")
            .Validate(
                o => o.GetSigningKeyBytes().Length >= JwtOptions.MinimumSigningKeyBytes,
                $"Jwt:SigningKey is missing or shorter than {JwtOptions.MinimumSigningKeyBytes} bytes. " +
                "Set it with 'dotnet user-secrets set Jwt:SigningKey <value>' or the Jwt__SigningKey environment variable.")
            .Validate(o => o.AccessTokenMinutes is >= 1 and <= 1440, "Jwt:AccessTokenMinutes must be between 1 and 1440.")
            .ValidateOnStart();

        services.AddOptions<AdminBootstrapOptions>()
            .Bind(configuration.GetSection(AdminBootstrapOptions.SectionName));

        services.AddSingleton<JwtTokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserAccountService, UserAccountService>();
    }

    private static void AddPersistence(IServiceCollection services)
    {
        // All scoped: they share the request's single ShopMateDbContext, so one SaveChanges/transaction covers them.
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IAuditTrail, AuditTrail>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<ICreditSaleRepository, CreditSaleRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IReportQueries, ReportQueries>();
        services.AddScoped<IShopRepository, ShopRepository>();
        services.AddScoped<ICreditLimitHistoryRepository, CreditLimitHistoryRepository>();
        services.AddScoped<ICreditSaleCorrectionRepository, CreditSaleCorrectionRepository>();

        services.AddSingleton<IReportRenderer, PdfReportRenderer>();
        services.AddSingleton<IReportRenderer, ExcelReportRenderer>();
    }
}
