namespace ShopMate.Business.Notifications;

public sealed class NotificationSettings
{
    public const string SectionName = "Notifications";

    /// <summary>
    /// A DUE_SOON reminder is created when an unpaid sale is due within this many days (0 = only on the due date).
    /// The requirements do not fix the lead time; the default of 2 days is a product decision.
    /// </summary>
    public int DueSoonDays { get; set; } = 2;

    /// <summary>How often the background service checks due dates. Default: every hour.</summary>
    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Allows the background service to be switched off (for example in tests).</summary>
    public bool BackgroundEnabled { get; set; } = true;
}
