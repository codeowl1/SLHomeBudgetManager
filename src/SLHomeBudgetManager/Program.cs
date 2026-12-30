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

        if (HasFlag(args, "--verify-all"))
        {
            return VerifyAll.Run();
        }

        for (var i = 0; i < VerifierCatalog.All.Length; i++)
        {
            if (HasFlag(args, VerifierCatalog.All[i].Flag))
            {
                return VerifierCatalog.All[i].Run();
            }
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
