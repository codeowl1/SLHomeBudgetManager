namespace SLHomeBudgetManager.Sync;

internal static class GoogleDriveBuildConfig
{
    public static string ClientId => FirstNonEmpty(
        Environment.GetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_ID"),
        GeneratedGoogleDriveConfig.ClientId);

    public static string ClientSecret => FirstNonEmpty(
        Environment.GetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_SECRET"),
        GeneratedGoogleDriveConfig.ClientSecret);

    public static bool IsConfigured
        => !string.IsNullOrWhiteSpace(ClientId)
            && !string.IsNullOrWhiteSpace(ClientSecret);

    private static string FirstNonEmpty(string? first, string? second)
    {
        if (!string.IsNullOrWhiteSpace(first))
        {
            return first.Trim();
        }

        return string.IsNullOrWhiteSpace(second) ? string.Empty : second.Trim();
    }
}
