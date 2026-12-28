namespace ShopMate.Data.Database.Configurations;

/// <summary>
/// SQL for a CHECK constraint that limits a string-stored enum column to the enum's names, so direct SQL changes
/// cannot store values the application does not know.
/// </summary>
internal static class EnumCheck
{
    public static string In<TEnum>(string column)
        where TEnum : struct, Enum
    {
        return $"[{column}] IN ({string.Join(", ", Enum.GetNames<TEnum>().Select(name => $"'{name}'"))})";
    }
}
