namespace SLHomeBudgetManager.Updates;

internal static class VersionParser
{
    public static bool TryParse(string? value, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = value.Trim();
        if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase))
        {
            text = text[1..];
        }

        var end = 0;
        while (end < text.Length && (char.IsAsciiDigit(text[end]) || text[end] == '.'))
        {
            end++;
        }

        text = text[..end].Trim('.');
        if (text.Length == 0)
        {
            return false;
        }

        if (!Version.TryParse(text, out var parsed) || parsed is null)
        {
            return false;
        }

        version = parsed;
        return true;
    }

    public static bool IsNewer(Version candidate, Version current) => candidate > current;
}
