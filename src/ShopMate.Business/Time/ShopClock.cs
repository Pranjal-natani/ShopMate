namespace ShopMate.Business.Time;

/// <summary>
/// The shop's calendar. Business dates (sale date, due date, "today" for overdue checks, payment date limits)
/// are calendar days in the configured shop time zone, never in the server's local time zone.
/// </summary>
public sealed class ShopClock(TimeProvider timeProvider, TimeZoneInfo timeZone)
{
    public TimeZoneInfo TimeZone => timeZone;

    /// <summary>Current instant in UTC, for audit timestamps (CreatedAt, ReadAt, ...).</summary>
    public DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).DateTime);

    /// <summary>The shop's calendar date of a stored UTC instant (for example a registration time).</summary>
    public DateOnly DateOf(DateTime utcInstant)
    {
        DateTime utc = DateTime.SpecifyKind(utcInstant, DateTimeKind.Utc);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, timeZone));
    }
}
