namespace SLHomeBudgetManager.Models;

public static class BudgetTimestamps
{
    public static readonly DateTimeOffset Migrated = DateTimeOffset.UnixEpoch;

    public static DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public static DateTimeOffset Normalize(DateTimeOffset value)
        => value == default ? Migrated : value.ToUniversalTime();

    public static DateTimeOffset Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Migrated;
        }

        return DateTimeOffset.TryParse(value, out var parsed) ? Normalize(parsed) : Migrated;
    }

    public static string Format(DateTimeOffset value)
        => Normalize(value).UtcDateTime.ToString("o");

    public static bool IsNewer(DateTimeOffset candidate, DateTimeOffset current)
        => Normalize(candidate) > Normalize(current);
}
