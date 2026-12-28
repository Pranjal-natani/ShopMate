using System.Globalization;

namespace ShopMate.Business.Formatting;

/// <summary>Culture-independent text for amounts and dates in messages, notifications and audit entries.</summary>
internal static class DisplayFormat
{
    public static string Money(decimal amount)
    {
        return amount.ToString("0.00", CultureInfo.InvariantCulture);
    }

    public static string Date(DateOnly date)
    {
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
