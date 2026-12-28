using System.Reflection;

namespace SLHomeBudgetManager.Updates;

internal static class AppVersion
{
    public static Version Current { get; }

    public static string Display { get; }

    public static string Informational { get; }

    static AppVersion()
    {
        var assembly = typeof(AppVersion).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        Informational = string.IsNullOrWhiteSpace(informational)
            ? assembly.GetName().Version?.ToString() ?? "0.1.0"
            : informational;

        var core = Informational.Split('+', 2)[0];
        Current = VersionParser.TryParse(core, out var parsed)
            ? parsed
            : assembly.GetName().Version ?? new Version(0, 1, 0);

        Display = "v" + Format(Current);
    }

    public static string Format(Version version)
    {
        if (version.Build >= 0 && version.Revision <= 0)
        {
            return version.ToString(3);
        }

        if (version.Build < 0)
        {
            return version.ToString(2);
        }

        return version.Revision == 0 ? version.ToString(3) : version.ToString();
    }
}
