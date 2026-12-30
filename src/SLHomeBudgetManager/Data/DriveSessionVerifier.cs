using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.Sync;
using SLHomeBudgetManager.Sync.Drive;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Data;

internal static class DriveSessionVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-drive-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            })
            .WithInterFont()
            .SetupWithoutStarting();

        using (AppLog.OverrideDirectory(Path.Combine(tempDir, "logs")))
        {
            try
            {
                failures += VerifyNeverConnectedPollIsQuiet(tempDir);
                failures += VerifyRestartRestoresTransport(tempDir);
                failures += VerifyMissingTokenNeedsReconnect(tempDir);
                failures += VerifyDisconnectedSidebar();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL drive session verifier crashed: " + ex);
                failures++;
            }
        }

        try
        {
            Directory.Delete(tempDir, recursive: true);
        }
        catch (IOException)
        {
        }

        if (failures == 0)
        {
            Console.WriteLine("Drive session verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " drive session verification check(s) failed.");
        return 1;
    }

    private static int VerifyNeverConnectedPollIsQuiet(string tempDir)
    {
        var failures = 0;
        AppLog.Clear();
        var setup = CreateDisconnectedCoordinator(tempDir, "never");
        failures += Expect(!setup.Coordinator.IsConnected, "never-connected coordinator stays disconnected");
        failures += Expect(!setup.Coordinator.NeedsReconnect, "never-connected coordinator does not ask to reconnect");
        failures += Expect(!setup.Coordinator.HasTransport, "never-connected coordinator has no transport");

        var polled = setup.Coordinator.PollAsync(setup.Archive, CancellationToken.None).GetAwaiter().GetResult();
        failures += Expect(polled is null, "disconnected poll returns no remote archive");
        failures += Expect(setup.Coordinator.Status == DriveSyncStatus.Disconnected, "disconnected poll leaves status disconnected");
        failures += Expect(string.IsNullOrWhiteSpace(setup.Coordinator.LastError), "disconnected poll leaves no error text");
        failures += Expect(string.IsNullOrWhiteSpace(AppLog.ReadAll()), "disconnected poll writes nothing to the log");

        var vm = CreateViewModel(setup);
        vm.PollDriveAsync().GetAwaiter().GetResult();
        failures += Expect(string.IsNullOrWhiteSpace(vm.DriveStatusText), "disconnected view model shows no sidebar sync status");
        failures += Expect(!vm.ShowSidebarSyncStatus, "disconnected sidebar hides the sync status line");
        failures += Expect(!vm.DriveStatusIsError, "disconnected poll is not treated as a sync error");
        failures += Expect(string.IsNullOrWhiteSpace(AppLog.ReadAll()), "disconnected view model poll writes nothing to the log");
        return failures;
    }

    private static int VerifyRestartRestoresTransport(string tempDir)
    {
        var failures = 0;
        AppLog.Clear();
        var first = CreateConnectedCoordinator(tempDir, "restart");
        failures += Expect(first.Coordinator.IsConnected, "connected coordinator is connected before restart");
        failures += Expect(first.Coordinator.HasTransport, "connected coordinator has a transport before restart");

        var restarted = ReopenCoordinator(tempDir, "restart", first.Transport);
        failures += Expect(restarted.IsConnected, "restart restores the saved connected state");
        failures += Expect(restarted.HasTransport, "restart rebuilds the Drive transport from the stored refresh token");
        failures += Expect(!restarted.NeedsReconnect, "restart with a stored token does not ask to reconnect");
        failures += Expect(restarted.Status == DriveSyncStatus.Synced, "restart marks the restored session as synced");

        var polled = restarted.PollAsync(first.Archive, CancellationToken.None).GetAwaiter().GetResult();
        failures += Expect(restarted.Status != DriveSyncStatus.Error, "restored poll does not enter a generic error state");
        failures += Expect(!AppLog.ReadAll().Contains("Google Drive is not connected.", StringComparison.Ordinal), "restored poll does not log a missing-transport error");
        _ = polled;
        return failures;
    }

    private static int VerifyMissingTokenNeedsReconnect(string tempDir)
    {
        var failures = 0;
        AppLog.Clear();
        var first = CreateConnectedCoordinator(tempDir, "reconnect");
        first.TokenStore.Clear();

        var restarted = ReopenCoordinator(tempDir, "reconnect", first.Transport);
        failures += Expect(!restarted.IsConnected, "missing refresh token is not treated as a live connection");
        failures += Expect(restarted.NeedsReconnect, "missing refresh token asks to reconnect Google Drive");
        failures += Expect(restarted.Status == DriveSyncStatus.NeedsReconnect, "missing refresh token uses the reconnect status");
        failures += Expect(!restarted.HasTransport, "missing refresh token does not rebuild a transport");

        var polled = restarted.PollAsync(first.Archive, CancellationToken.None).GetAwaiter().GetResult();
        failures += Expect(polled is null, "reconnect poll does not fetch remote data");
        failures += Expect(restarted.Status == DriveSyncStatus.NeedsReconnect, "reconnect poll keeps the reconnect status");
        failures += Expect(restarted.Status != DriveSyncStatus.Error, "reconnect poll is not a generic error");

        var vm = CreateViewModel(new SessionSetup(restarted, first.LocalStore, first.Archive));
        failures += Expect(vm.NeedsDriveReconnect, "view model shows the reconnect state");
        failures += Expect(vm.DriveStatusText == "Reconnect", "sidebar asks to reconnect instead of showing Error");
        failures += Expect(!vm.DriveStatusIsError, "reconnect state is not a generic error");
        failures += Expect(!vm.IsDriveSyncActive, "reconnect state does not keep sync active");
        failures += Expect(!vm.ShowSyncNowButton, "reconnect state hides Sync now");
        return failures;
    }

    private static int VerifyDisconnectedSidebar()
    {
        var failures = 0;
        var window = App.CreateMainWindow("dashboard", checkForUpdatesOnStartup: false);
        window.Width = 1440;
        window.Height = 980;
        window.WindowState = WindowState.Normal;
        window.Show();
        PumpUntilSettled();

        try
        {
            var vm = window.DataContext as MainWindowViewModel
                ?? throw new InvalidOperationException("Main window view model missing.");
            failures += Expect(!vm.ShowSidebarSyncStatus, "default disconnected window hides sidebar sync status");
            failures += Expect(string.IsNullOrWhiteSpace(vm.DriveStatusText), "default disconnected window has no sync status text");
            failures += Expect(!vm.ShowSyncNowButton, "default disconnected window hides Sync now");
            failures += Expect(vm.ShowFullWidthSettingsButton, "default disconnected window keeps Settings full width");
            failures += Expect(!FindVisibleStatus(window, "Error"), "default disconnected sidebar does not show Error");
            failures += Expect(!FindVisibleStatus(window, "Reconnect"), "default disconnected sidebar does not ask to reconnect");
            failures += Expect(!FindVisibleButton(window, "Sync now"), "default disconnected sidebar does not show Sync now");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static SessionSetup CreateDisconnectedCoordinator(string tempDir, string name)
    {
        var localStore = new BudgetStore(Path.Combine(tempDir, name + "-local.json"));
        var archive = localStore.LoadOrSeed();
        var coordinator = new DriveSyncCoordinator(
            localStore,
            new BudgetStore(Path.Combine(tempDir, name + "-cache.json")),
            new DriveTokenStore(Path.Combine(tempDir, name + "-token.bin"), new LocalFileKeyTokenProtector(Path.Combine(tempDir, name + "-token.key"))),
            Path.Combine(tempDir, name + "-settings.json"));
        return new SessionSetup(coordinator, localStore, archive);
    }

    private static ConnectedSession CreateConnectedCoordinator(string tempDir, string name)
    {
        var localStore = new BudgetStore(Path.Combine(tempDir, name + "-local.json"));
        var cacheStore = new BudgetStore(Path.Combine(tempDir, name + "-cache.json"));
        var tokenStore = new DriveTokenStore(
            Path.Combine(tempDir, name + "-token.bin"),
            new LocalFileKeyTokenProtector(Path.Combine(tempDir, name + "-token.key")));
        var settingsPath = Path.Combine(tempDir, name + "-settings.json");
        var archive = localStore.LoadOrSeed();
        cacheStore.Save(archive, stampLocalEdits: false);

        var transport = new InMemoryDriveTransport();
        var coordinator = new DriveSyncCoordinator(localStore, cacheStore, tokenStore, settingsPath);
        coordinator.AttachTransport(transport, "refresh-token", "scotty@example.com");
        coordinator.CreateSharedBudgetAsync(archive, CancellationToken.None).GetAwaiter().GetResult();
        return new ConnectedSession(coordinator, localStore, tokenStore, transport, archive);
    }

    private static DriveSyncCoordinator ReopenCoordinator(string tempDir, string name, InMemoryDriveTransport transport)
    {
        var coordinator = new DriveSyncCoordinator(
            new BudgetStore(Path.Combine(tempDir, name + "-local.json")),
            new BudgetStore(Path.Combine(tempDir, name + "-cache.json")),
            new DriveTokenStore(
                Path.Combine(tempDir, name + "-token.bin"),
                new LocalFileKeyTokenProtector(Path.Combine(tempDir, name + "-token.key"))),
            Path.Combine(tempDir, name + "-settings.json"));
        coordinator.UseTransportFactory(() => transport);
        coordinator.RestoreSession();
        return coordinator;
    }

    private static MainWindowViewModel CreateViewModel(SessionSetup setup)
        => new(setup.Archive, setup.LocalStore, checkForUpdatesOnStartup: false, setup.Coordinator);

    private static bool FindVisibleStatus(MainWindow window, string text)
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

    private static bool FindVisibleButton(MainWindow window, string name)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Button button
                && button.IsEffectivelyVisible
                && string.Equals(Avalonia.Automation.AutomationProperties.GetName(button), name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static void PumpUntilSettled()
    {
        for (var i = 0; i < 12; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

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

    private sealed record SessionSetup(DriveSyncCoordinator Coordinator, BudgetStore LocalStore, BudgetArchive Archive);

    private sealed record ConnectedSession(
        DriveSyncCoordinator Coordinator,
        BudgetStore LocalStore,
        DriveTokenStore TokenStore,
        InMemoryDriveTransport Transport,
        BudgetArchive Archive);
}
