using ShopMate.Business.Notifications;

namespace ShopMate.Server.Background;

/// <summary>
/// Scheduled due-date check: runs once at startup and then every Notifications:CheckInterval.
/// Each run uses a fresh DI scope (its own DbContext). Failures are logged and retried on the next run.
/// </summary>
public sealed class DueDateReminderWorker(
    IServiceScopeFactory scopeFactory,
    NotificationSettings settings,
    ILogger<DueDateReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.BackgroundEnabled)
        {
            logger.LogInformation("Due-date reminder service is disabled (Notifications:BackgroundEnabled = false).");
            return;
        }

        using PeriodicTimer timer = new(settings.CheckInterval);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            using IServiceScope scope = scopeFactory.CreateScope();
            DueDateNotificationService service = scope.ServiceProvider.GetRequiredService<DueDateNotificationService>();
            DueDateCheckResult result = await service.RunAsync(stoppingToken);

            if (result.DueSoonCreated + result.OverdueCreated > 0 || result.SkippedBecauseOfConcurrentRun)
            {
                logger.LogInformation(
                    "Due-date check for {Today}: {DueSoon} due-soon and {Overdue} overdue notifications created (skipped: {Skipped}).",
                    result.Today, result.DueSoonCreated, result.OverdueCreated, result.SkippedBecauseOfConcurrentRun);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Application is shutting down.
        }
        catch (Exception exception)
        {
            // For example the database is temporarily unavailable; the next run retries.
            logger.LogError(exception, "Due-date check failed.");
        }
    }
}
