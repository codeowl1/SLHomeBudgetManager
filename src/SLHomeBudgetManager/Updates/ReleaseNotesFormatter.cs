using System.Globalization;
using System.Text;

namespace SLHomeBudgetManager.Updates;

internal static class ReleaseNotesFormatter
{
    public const string EmptyFallback = "No release notes provided.";

    public static string ToDisplayText(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return EmptyFallback;
        }

        var text = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
        var lines = text.Split('\n');
        var builder = new StringBuilder(text.Length);

        for (var i = 0; i < lines.Length; i++)
        {
            var line = FormatLine(lines[i]);
            if (builder.Length > 0)
            {
                builder.Append('\n');
            }

            builder.Append(line);
        }

        var result = builder.ToString().Trim();
        return string.IsNullOrWhiteSpace(result) ? EmptyFallback : result;
    }

    public static string FormatPublishedAt(string? publishedAt)
    {
        if (string.IsNullOrWhiteSpace(publishedAt))
        {
            return string.Empty;
        }

        if (!DateTimeOffset.TryParse(publishedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var timestamp))
        {
            return string.Empty;
        }

        return "Published " + timestamp.UtcDateTime.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
    }

    private static string FormatLine(string raw)
    {
        var line = raw.TrimEnd();
        var trimmed = line.TrimStart();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        trimmed = StripHeading(trimmed);
        trimmed = StripListMarker(trimmed);
        return UnwrapInlineMarkdown(trimmed);
    }

    private static string StripHeading(string line)
    {
        var index = 0;
        while (index < line.Length && line[index] == '#')
        {
            index++;
        }

        if (index == 0 || index >= line.Length || line[index] != ' ')
        {
            return line;
        }

        return line[(index + 1)..].TrimStart();
    }

    private static string StripListMarker(string line)
    {
        if (line.StartsWith("* ", StringComparison.Ordinal) || line.StartsWith("- ", StringComparison.Ordinal))
        {
            return "• " + line[2..];
        }

        return line;
    }

    private static string UnwrapInlineMarkdown(string line)
    {
        var withoutBold = line.Replace("**", string.Empty, StringComparison.Ordinal)
            .Replace("__", string.Empty, StringComparison.Ordinal);
        return UnwrapLinks(withoutBold);
    }

    private static string UnwrapLinks(string line)
    {
        var builder = new StringBuilder(line.Length);
        var index = 0;
        while (index < line.Length)
        {
            var open = line.IndexOf('[', index);
            if (open < 0)
            {
                builder.Append(line[index..]);
                break;
            }

            var close = line.IndexOf(']', open + 1);
            if (close < 0 || close + 1 >= line.Length || line[close + 1] != '(')
            {
                builder.Append(line[index..]);
                break;
            }

            var end = line.IndexOf(')', close + 2);
            if (end < 0)
            {
                builder.Append(line[index..]);
                break;
            }

            builder.Append(line[index..open]);
            builder.Append(line[(open + 1)..close]);
            index = end + 1;
        }

        return builder.ToString();
    }
}
