namespace ShopMate.Tests;

/// <summary>A manually controlled clock. Starts at 2026-12-20 12:00 in India (06:30 UTC).</summary>
public sealed class TestClock : TimeProvider
{
    public static readonly DateOnly StartDate = new(2026, 12, 20);

    public DateTimeOffset Now { get; set; } = new(2026, 12, 20, 6, 30, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow()
    {
        return Now;
    }

    public void AdvanceDays(int days)
    {
        Now = Now.AddDays(days);
    }
}
