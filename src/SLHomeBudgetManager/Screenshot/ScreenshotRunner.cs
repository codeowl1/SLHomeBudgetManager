using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Screenshot;

internal static class ScreenshotRunner
{
    public static int Run(string[] args)
    {
        var outputDir = ReadOption(args, "--out") ?? Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(outputDir);

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            })
            .WithInterFont()
            .SetupWithoutStarting();

        Capture(outputDir, "dashboard", "dashboard.png", 1440, 980);
        Capture(outputDir, "living-expenses", "living-expenses-detail.png", 1440, 1280);
        Capture(outputDir, "debt", "debt-detail.png", 1440, 900);
        Capture(outputDir, "income", "income-detail.png", 1440, 900);
        Capture(outputDir, "living-expenses", "add-item.png", 1440, 1280, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.CategoryPage?.BeginAdd();
                if (vm.CategoryPage is not null)
                {
                    vm.CategoryPage.Editor.Name = "Garden mulch";
                    vm.CategoryPage.Editor.AmountText = "180";
                }
            }
        });
        Capture(outputDir, "income", "edit-item.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm && vm.CategoryPage is not null)
            {
                var first = vm.CategoryPage.VisibleLines.Count > 0 ? vm.CategoryPage.VisibleLines[0] : null;
                if (first is not null)
                {
                    vm.CategoryPage.EditItemCommand.Execute(first.Id);
                    vm.CategoryPage.Editor.Name = first.Name;
                }
            }
        });
        return 0;
    }

    private static void Capture(
        string outputDir,
        string pageId,
        string fileName,
        double width,
        double height,
        Action<MainWindow>? afterShow = null)
    {
        var window = App.CreateMainWindow(pageId, checkForUpdatesOnStartup: false);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();

        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();

        afterShow?.Invoke(window);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();

        var frame = window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("Headless renderer produced no frame for " + pageId);

        var path = Path.Combine(outputDir, fileName);
        frame.Save(path);
        window.Close();
        Console.WriteLine("Wrote " + path);
    }

    private static string? ReadOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.Ordinal))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
