using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Sync;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Data;

internal static class CloudSyncVerifier
{
    private const string UnconfiguredMessage = MainWindowViewModel.DriveUnconfiguredMessageText;
    private static readonly Color MutedForeground = Color.Parse("#5C6B73");
    private static readonly Color ErrorForeground = Color.Parse("#C23B3B");

    public static int Run()
    {
        var failures = 0;

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            })
            .WithInterFont()
            .SetupWithoutStarting();

        try
        {
            failures += VerifyUnconfiguredTab();
            failures += VerifyConfiguredPreviewTab();
            failures += VerifyConnectedSyncCopy();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL cloud sync verifier crashed: " + ex);
            failures++;
        }

        if (failures == 0)
        {
            Console.WriteLine("Cloud Sync verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " cloud sync verification check(s) failed.");
        return 1;
    }

    private static int VerifyUnconfiguredTab()
    {
        var failures = 0;
        if (GoogleDriveBuildConfig.IsConfigured)
        {
            Console.WriteLine("SKIP unconfigured Cloud Sync tab because this build has Google Drive credentials.");
            return 0;
        }

        var window = OpenCloudSyncTab();
        try
        {
            var vm = RequireViewModel(window);
            failures += Expect(vm.ShowDriveUnconfiguredMessage, "unconfigured build shows the Cloud Sync info line");
            failures += Expect(!vm.CanConnectGoogleDrive, "unconfigured build cannot connect Google Drive");
            failures += Expect(!vm.ConnectGoogleDriveCommand.CanExecute(null), "Connect Google Drive command is disabled when unconfigured");
            failures += Expect(
                string.Equals(vm.ConnectGoogleDriveTooltip, UnconfiguredMessage, StringComparison.Ordinal),
                "unconfigured Connect Google Drive tooltip explains the missing credentials");
            failures += Expect(string.IsNullOrWhiteSpace(vm.DriveErrorText), "unconfigured Cloud Sync tab starts with no error text");

            var messages = FindVisibleMessageBlocks(window);
            failures += Expect(messages.Count == 1, "unconfigured Cloud Sync tab shows the message once");
            if (messages.Count == 1)
            {
                failures += Expect(IsMuted(messages[0]), "unconfigured Cloud Sync message uses muted info colour");
                failures += Expect(!IsErrorRed(messages[0]), "unconfigured Cloud Sync message is not error red");
            }

            var connect = FindConnectButton(window);
            failures += Expect(connect is not null, "unconfigured Cloud Sync tab shows Connect Google Drive");
            if (connect is not null)
            {
                failures += Expect(!connect.IsEnabled && !connect.IsEffectivelyEnabled, "Connect Google Drive is disabled when unconfigured");
                failures += Expect(
                    string.Equals(ToolTip.GetTip(connect) as string, UnconfiguredMessage, StringComparison.Ordinal),
                    "disabled Connect Google Drive button keeps the unconfigured tooltip");
                Click(window, connect);
                PumpUntilSettled(window);
            }

            vm.ConnectGoogleDriveCommand.Execute(null);
            PumpUntilSettled(window);

            failures += Expect(string.IsNullOrWhiteSpace(vm.DriveErrorText), "clicking or executing Connect while unconfigured does not add an error line");
            failures += Expect(FindVisibleMessageBlocks(window).Count == 1, "unconfigured Cloud Sync tab still shows the message once after Connect");
            failures += Expect(!vm.HasDriveErrorText, "unconfigured Cloud Sync tab does not show a second error copy of the message");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyConfiguredPreviewTab()
    {
        var failures = 0;
        var window = OpenWindow();
        try
        {
            var vm = RequireViewModel(window);
            vm.ShowPreviewDriveDisconnected();
            vm.OpenSettingsCommand.Execute(null);
            vm.SelectCloudSyncTabCommand.Execute(null);
            PumpUntilSettled(window);

            failures += Expect(vm.IsDriveBuildConfigured, "configured preview treats Drive sync as available");
            failures += Expect(!vm.ShowDriveUnconfiguredMessage, "configured Cloud Sync tab hides the unconfigured message");
            failures += Expect(vm.CanConnectGoogleDrive, "configured disconnected Cloud Sync tab can connect");
            failures += Expect(vm.ConnectGoogleDriveCommand.CanExecute(null), "Connect Google Drive command stays enabled when configured");
            failures += Expect(vm.ConnectGoogleDriveTooltip is null, "configured Connect Google Drive button has no unconfigured tooltip");
            failures += Expect(FindVisibleMessageBlocks(window).Count == 0, "configured Cloud Sync tab does not show the unconfigured message");

            var connect = FindConnectButton(window);
            failures += Expect(connect is not null, "configured disconnected Cloud Sync tab shows Connect Google Drive");
            if (connect is not null)
            {
                failures += Expect(connect.IsEnabled && connect.IsEffectivelyEnabled, "Connect Google Drive stays enabled when configured");
                failures += Expect(ToolTip.GetTip(connect) is null, "configured Connect Google Drive button has no tooltip");
            }
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyConnectedSyncCopy()
    {
        var failures = 0;
        var window = OpenWindow();
        try
        {
            var vm = RequireViewModel(window);
            vm.ShowPreviewDriveConnected("scotty@example.com", "Last synced 6:32 PM");
            vm.OpenSettingsCommand.Execute(null);
            vm.SelectCloudSyncTabCommand.Execute(null);
            PumpUntilSettled(window);

            failures += Expect(vm.ShowSyncNowButton, "connected preview shows the Sync now button");
            failures += Expect(!vm.ShowFullWidthSettingsButton, "connected preview splits Sync now and Settings");
            failures += Expect(
                FindVisibleText(window, "Share one budget file with another Google account. The app still works offline from a local cache. It syncs when the app opens, when you save, and when you press Sync now."),
                "connected Cloud Sync tab explains open, save, and Sync now");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static bool FindVisibleText(MainWindow window, string text)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is TextBlock block
                && block.IsEffectivelyVisible
                && string.Equals(block.Text, text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static MainWindow OpenCloudSyncTab()
    {
        var window = OpenWindow();
        var vm = RequireViewModel(window);
        vm.OpenSettingsCommand.Execute(null);
        vm.SelectCloudSyncTabCommand.Execute(null);
        PumpUntilSettled(window);
        return window;
    }

    private static MainWindow OpenWindow()
    {
        var window = App.CreateMainWindow("dashboard", checkForUpdatesOnStartup: false);
        window.Width = 1440;
        window.Height = 980;
        window.WindowState = WindowState.Normal;
        window.Show();
        PumpUntilSettled(window);
        return window;
    }

    private static List<TextBlock> FindVisibleMessageBlocks(MainWindow window)
    {
        var matches = new List<TextBlock>();
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is TextBlock block
                && block.IsEffectivelyVisible
                && block.Bounds.Height > 0
                && string.Equals(block.Text, UnconfiguredMessage, StringComparison.Ordinal))
            {
                matches.Add(block);
            }
        }

        return matches;
    }

    private static Button? FindConnectButton(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Button button
                && button.IsEffectivelyVisible
                && button.Bounds.Height > 0
                && (string.Equals(AutomationProperties.GetName(button), "Connect Google Drive", StringComparison.Ordinal)
                    || (button.Content is string text && string.Equals(text, "Connect Google Drive", StringComparison.Ordinal))))
            {
                return button;
            }
        }

        return null;
    }

    private static void Click(MainWindow window, Button button)
    {
        var origin = button.TranslatePoint(new Point(0, 0), window);
        if (origin is null)
        {
            return;
        }

        var point = new Point(
            origin.Value.X + (button.Bounds.Width / 2),
            origin.Value.Y + (button.Bounds.Height / 2));
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
    }

    private static bool IsMuted(TextBlock block)
        => TryGetColor(block.Foreground, out var color) && color == MutedForeground;

    private static bool IsErrorRed(TextBlock block)
        => TryGetColor(block.Foreground, out var color) && color == ErrorForeground;

    private static bool TryGetColor(IBrush? brush, out Color color)
    {
        if (brush is ISolidColorBrush solid)
        {
            color = solid.Color;
            return true;
        }

        color = default;
        return false;
    }

    private static void PumpUntilSettled(MainWindow window)
    {
        for (var i = 0; i < 12; i++)
        {
            Pump();
        }

        _ = window;
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static MainWindowViewModel RequireViewModel(MainWindow window)
        => window.DataContext as MainWindowViewModel
            ?? throw new InvalidOperationException("Main window view model missing.");

    private static int Expect(bool condition, string name)
    {
        if (condition)
        {
            Console.WriteLine("PASS " + name);
            return 0;
        }

        Console.Error.WriteLine("FAIL " + name);
        return 1;
    }
}
