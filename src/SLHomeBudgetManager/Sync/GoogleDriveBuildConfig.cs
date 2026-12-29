namespace SLHomeBudgetManager.Sync;

internal static class GoogleDriveBuildConfig
{
    public static string ClientId => FirstNonEmpty(
        Environment.GetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_ID"),
        GeneratedGoogleDriveConfig.ClientId);

    public static string ClientSecret => FirstNonEmpty(
        Environment.GetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_SECRET"),
        GeneratedGoogleDriveConfig.ClientSecret);

    public static string ApiKey => FirstNonEmpty(
        Environment.GetEnvironmentVariable("GOOGLE_DRIVE_API_KEY"),
        GeneratedGoogleDriveConfig.ApiKey);

    public static string ProjectNumber => FirstNonEmpty(
        Environment.GetEnvironmentVariable("GOOGLE_DRIVE_PROJECT_NUMBER"),
        GeneratedGoogleDriveConfig.ProjectNumber);

    public static bool IsConfigured
        => !string.IsNullOrWhiteSpace(ClientId)
            && !string.IsNullOrWhiteSpace(ClientSecret)
            && !string.IsNullOrWhiteSpace(ApiKey)
            && !string.IsNullOrWhiteSpace(ProjectNumber);

    private static string FirstNonEmpty(string? first, string? second)
    {
        if (!string.IsNullOrWhiteSpace(first))
        {
            return first.Trim();
        }

        return string.IsNullOrWhiteSpace(second) ? string.Empty : second.Trim();
    }
}
