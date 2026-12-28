using System.Diagnostics;

namespace SLHomeBudgetManager.Updates;

internal static class BrowserLauncher
{
    public static void Open(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception)
        {
            // Opening a browser is best-effort; a missing handler should not crash the app.
        }
    }
}
