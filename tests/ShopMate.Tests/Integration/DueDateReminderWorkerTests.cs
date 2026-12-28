using System.Net;

using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Data.Database;

namespace ShopMate.Tests.Integration;

/// <summary>
/// Host with the real background service (DueDateReminderWorker) on a 5-second schedule. The first save of an OVERDUE
/// notification is made to fail, as a database outage would.
/// </summary>
public sealed class WorkerApiFactory : ShopMateApiFactory
{
    private int _remainingFailures = 1;

    public int FailedSaves { get; private set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Notifications:BackgroundEnabled", "true");
        builder.UseSetting("Notifications:CheckInterval", "00:00:05");
    }

    protected override void ConfigureDbContext(DbContextOptionsBuilder options)
    {
        options.AddInterceptors(new FailFirstOverdueSave(this));
    }

    private sealed class FailFirstOverdueSave(WorkerApiFactory owner) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            bool overdue = eventData.Context!.ChangeTracker.Entries<Notification>()
                .Any(e => e.State == EntityState.Added && e.Entity.Type == NotificationType.Overdue);
            if (overdue && Interlocked.Decrement(ref owner._remainingFailures) >= 0)
            {
                owner.FailedSaves++;
                throw new InvalidOperationException("Simulated database outage during the due-date check.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}

public class DueDateReminderWorkerTests(WorkerApiFactory factory) : IClassFixture<WorkerApiFactory>
{
    [Fact]
    public async Task Worker_runs_on_its_schedule_survives_a_failed_run_and_creates_each_notification_once()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(factory);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        // A sale that is paid in full gets no reminders (FIFO pays this older sale first).
        int paidCustomer = await TestApi.CreateCustomerAsync(shopkeeper);
        int paidSale = (await TestApi.RecordSaleOkAsync(shopkeeper, paidCustomer, (product, 1m))).GetProperty("saleId").GetInt32();
        await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, paidCustomer, 100m));
        int saleId = (await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (product, 1m))).GetProperty("saleId").GetInt32();

        // Nothing is due yet: scheduled runs create no reminders for this sale.
        await Task.Delay(TimeSpan.FromSeconds(6));
        Assert.Equal(0, await CountAsync(saleId, NotificationType.Overdue));

        factory.Clock.AdvanceDays(8); // due date + 1: overdue
        int overdue = 0;
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (overdue == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500));
            overdue = await CountAsync(saleId, NotificationType.Overdue);
        }

        // The first attempt failed (logged, no crash); a later scheduled run succeeded.
        Assert.Equal(1, factory.FailedSaves);
        Assert.Equal(1, overdue);

        // Further runs do not create it again, and the fully paid sale never gets one.
        await Task.Delay(TimeSpan.FromSeconds(6));
        Assert.Equal(1, await CountAsync(saleId, NotificationType.Overdue));
        Assert.Equal(0, await CountAsync(paidSale, NotificationType.Overdue) + await CountAsync(paidSale, NotificationType.DueSoon));
        Assert.Equal(HttpStatusCode.OK, (await shopkeeper.GetAsync("/api/customers")).StatusCode); // the host is still serving
    }

    private async Task<int> CountAsync(int saleId, NotificationType type)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        return await db.Notifications.CountAsync(n => n.CreditSaleId == saleId && n.Type == type);
    }
}
