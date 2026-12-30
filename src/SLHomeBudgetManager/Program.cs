using System;
using Avalonia;
using SLHomeBudgetManager.Data;
using SLHomeBudgetManager.Screenshot;
using SLHomeBudgetManager.Updates;

namespace SLHomeBudgetManager;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (HasFlag(args, "--screenshot"))
        {
            return ScreenshotRunner.Run(args);
        }

        if (HasFlag(args, "--verify-updates"))
        {
            return UpdateCheckVerifier.Run();
        }

        if (HasFlag(args, "--verify-crud"))
        {
            return CrudVerifier.Run();
        }

        if (HasFlag(args, "--verify-history"))
        {
            return HistoryVerifier.Run();
        }

        if (HasFlag(args, "--verify-backup"))
        {
            return BackupVerifier.Run();
        }

        if (HasFlag(args, "--verify-bulk-assign"))
        {
            return BulkAssignVerifier.Run();
        }

        if (HasFlag(args, "--verify-remaining-colour"))
        {
            return RemainingColourVerifier.Run();
        }

        if (HasFlag(args, "--verify-unsaved-changes"))
        {
            return UnsavedChangesVerifier.Run();
        }

        if (HasFlag(args, "--verify-autofocus"))
        {
            return AutofocusVerifier.Run();
        }

        if (HasFlag(args, "--verify-sync"))
        {
            return SyncVerifier.Run();
        }

        if (HasFlag(args, "--verify-cloud-sync"))
        {
            return CloudSyncVerifier.Run();
        }

        if (HasFlag(args, "--verify-reset"))
        {
            return ResetVerifier.Run();
        }

        if (HasFlag(args, "--verify-drive-session"))
        {
            return DriveSessionVerifier.Run();
        }

        if (HasFlag(args, "--verify-sync-convergence"))
        {
            return SyncConvergenceVerifier.Run();
        }

        if (HasFlag(args, "--verify-sync-status"))
        {
            return SyncStatusVerifier.Run();
        }

        if (HasFlag(args, "--verify-about"))
        {
            return AboutVerifier.Run();
        }

        if (HasFlag(args, "--verify-edit-session"))
        {
            return EditSessionVerifier.Run();
        }

        AppInstanceMutex.Acquire();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static bool HasFlag(string[] args, string flag)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
