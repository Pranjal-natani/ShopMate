using ShopMate.Business.Auth;
using ShopMate.Business.Customers;
using ShopMate.Business.Entities;
using ShopMate.Business.Ledger;
using ShopMate.Business.Notifications;
using ShopMate.Business.Payments;
using ShopMate.Business.Products;
using ShopMate.Business.Reports;
using ShopMate.Business.Sales;
using ShopMate.Business.Shops;
using ShopMate.Business.Time;
using ShopMate.Server.Background;

namespace ShopMate.Server.Extensions;

public static class BusinessServiceExtensions
{
    private const string DefaultTimeZoneId = "Asia/Kolkata";

    /// <summary>An unknown time zone or invalid notification settings stop the application at startup.</summary>
    public static IServiceCollection AddBusinessServices(this IServiceCollection services, IConfiguration configuration)
    {
        string timeZoneId = configuration["Shop:TimeZoneId"] is { Length: > 0 } configured ? configured : DefaultTimeZoneId;
        TimeZoneInfo timeZone;
        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException exception)
        {
            throw new InvalidOperationException($"Shop:TimeZoneId '{timeZoneId}' is not a known time zone.", exception);
        }

        services.AddSingleton(provider => new ShopClock(provider.GetRequiredService<TimeProvider>(), timeZone));

        NotificationSettings notificationSettings =
            configuration.GetSection(NotificationSettings.SectionName).Get<NotificationSettings>() ?? new NotificationSettings();
        if (notificationSettings.DueSoonDays is < 0 or > CreditSale.CreditPeriodDays)
        {
            throw new InvalidOperationException(
                $"Notifications:DueSoonDays must be between 0 and {CreditSale.CreditPeriodDays}.");
        }

        if (notificationSettings.CheckInterval < TimeSpan.FromSeconds(5))
        {
            throw new InvalidOperationException("Notifications:CheckInterval must be at least 5 seconds.");
        }

        services.AddSingleton(notificationSettings);

        services.AddScoped<CustomerService>();
        services.AddScoped<ProductService>();
        services.AddScoped<CreditSaleService>();
        services.AddScoped<PaymentService>();
        services.AddScoped<SaleCorrectionService>();
        services.AddScoped<PaymentReversalService>();
        services.AddScoped<LedgerService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<DueDateNotificationService>();
        services.AddScoped<ReportService>();
        services.AddScoped<ShopService>();
        services.AddSingleton<ShopInitializationState>();
        services.AddScoped<AccountManagementService>();

        services.AddHostedService<DueDateReminderWorker>();
        return services;
    }
}
