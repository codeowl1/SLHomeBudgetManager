using System.Net.Sockets;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Sync;
using SLHomeBudgetManager.Sync.OAuth;
using System.Text.Json;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Data;

internal static class DrivePickerVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-drive-picker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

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
            failures += VerifyAuthorizeUrls();
            failures += VerifyCallbackParsing();
            failures += VerifyDriveAboutEmailJson();
            failures += VerifyLoopbackIgnoresStrayConnections();
            failures += VerifyTimeouts(tempDir);
            failures += VerifyConfiguredWithoutPickerSecrets();
            failures += VerifyChoiceBeforeBrowser();
            failures += VerifyCancelWaitUi();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL drive picker verifier crashed: " + ex);
            failures++;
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
            Console.WriteLine("Drive picker verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " drive picker verification check(s) failed.");
        return 1;
    }

    private static int VerifyAuthorizeUrls()
    {
        var failures = 0;
        var picker = GoogleOAuthProtocol.CreatePickerAuthorizeUrl(
            "client-id",
            "http://127.0.0.1:1234/",
            "challenge",
            "state-token");
        failures += Expect(picker.Contains("trigger_onepick=true", StringComparison.Ordinal), "picker URL enables the desktop picker");
        failures += Expect(picker.Contains("prompt=consent", StringComparison.Ordinal), "picker URL asks for consent");
        failures += Expect(picker.Contains("code_challenge_method=S256", StringComparison.Ordinal), "picker URL keeps PKCE");
        failures += Expect(
            picker.Contains(Uri.EscapeDataString(GoogleOAuthClient.DriveFileScope), StringComparison.Ordinal),
            "picker URL requests drive.file");
        failures += Expect(!picker.Contains("openid", StringComparison.Ordinal), "picker URL does not combine drive.file with openid");
        failures += Expect(!picker.Contains("email", StringComparison.Ordinal), "picker URL does not combine drive.file with email");
        failures += Expect(
            picker.Contains("mimetypes=" + Uri.EscapeDataString("application/json"), StringComparison.Ordinal),
            "picker URL filters to JSON files");

        var connect = GoogleOAuthProtocol.CreateConnectAuthorizeUrl(
            "client-id",
            "http://127.0.0.1:1234/",
            "challenge",
            "state-token");
        failures += Expect(!connect.Contains("trigger_onepick", StringComparison.Ordinal), "create-new sign-in does not open the picker");
        failures += Expect(connect.Contains("openid", StringComparison.Ordinal), "create-new sign-in still requests openid");
        failures += Expect(connect.Contains("email", StringComparison.Ordinal), "create-new sign-in still requests email");
        failures += Expect(connect.Contains("prompt=consent", StringComparison.Ordinal), "create-new sign-in still asks for consent");
        return failures;
    }

    private static int VerifyCallbackParsing()
    {
        var failures = 0;
        var success = GoogleOAuthProtocol.Evaluate(
            GoogleOAuthProtocol.ParseCallback("code=abc&picked_file_ids=file-1&state=good"),
            "good",
            requirePickedFile: true);
        failures += Expect(success.Kind == GoogleOAuthCallbackKind.Success, "picker callback with code and file id succeeds");
        failures += Expect(success.FileId == "file-1", "picker callback keeps the picked file id");

        var cancel = GoogleOAuthProtocol.Evaluate(
            GoogleOAuthProtocol.ParseCallback("error=access_denied&state=good"),
            "good",
            requirePickedFile: true);
        failures += Expect(cancel.Kind == GoogleOAuthCallbackKind.Cancelled, "picker cancel is reported as cancelled");

        var missing = GoogleOAuthProtocol.Evaluate(
            GoogleOAuthProtocol.ParseCallback("code=abc&state=good"),
            "good",
            requirePickedFile: true);
        failures += Expect(missing.Kind == GoogleOAuthCallbackKind.MissingPickedFile, "picker callback without picked_file_ids fails cleanly");

        var mismatch = GoogleOAuthProtocol.Evaluate(
            GoogleOAuthProtocol.ParseCallback("code=abc&picked_file_ids=file-1&state=other"),
            "good",
            requirePickedFile: true);
        failures += Expect(mismatch.Kind == GoogleOAuthCallbackKind.StateMismatch, "picker callback with the wrong state fails cleanly");

        var empty = GoogleOAuthProtocol.Evaluate(
            GoogleOAuthProtocol.ParseCallback(string.Empty),
            "good",
            requirePickedFile: true);
        failures += Expect(empty.Kind == GoogleOAuthCallbackKind.Ignore, "empty loopback query is ignored");
        failures += Expect(!GoogleOAuthProtocol.LooksLikeCallback("/", string.Empty), "bare loopback GET is not treated as a callback");
        failures += Expect(!GoogleOAuthProtocol.LooksLikeCallback("/favicon.ico", string.Empty), "favicon requests are not treated as a callback");
        return failures;
    }

    private static int VerifyDriveAboutEmailJson()
    {
        var about = System.Text.Json.JsonSerializer.Deserialize(
            """{"user":{"emailAddress":"annie@example.com","displayName":"Annie"}}""",
            GoogleDriveJsonContext.Default.DriveAboutResponse);
        return Expect(
            string.Equals(about?.User?.EmailAddress, "annie@example.com", StringComparison.Ordinal),
            "Drive about.get JSON exposes the connected account email");
    }

    private static int VerifyLoopbackIgnoresStrayConnections()
    {
        var failures = 0;
        using var server = new LoopbackServer();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var wait = GoogleOAuthClient.WaitForCallbackAsync(server, "good-state", requirePickedFile: true, timeout.Token);
        Thread.Sleep(40);

        CloseWithoutRequest(server.Port);
        SendRaw(server.Port, "GET /favicon.ico HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
        SendRaw(server.Port, "GET / HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
        SendRaw(
            server.Port,
            "GET /?code=picked-code&picked_file_ids=budget-file&state=good-state HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");

        var result = wait.GetAwaiter().GetResult();
        failures += Expect(result.Kind == GoogleOAuthCallbackKind.Success, "loopback keeps waiting after stray or empty connections");
        failures += Expect(result.FileId == "budget-file", "loopback returns the picked file after stray connections");
        failures += Expect(result.Code == "picked-code", "loopback returns the authorization code after stray connections");
        return failures;
    }

    private static int VerifyTimeouts(string tempDir)
    {
        var failures = 0;
        var coordinator = new DriveSyncCoordinator(
            new BudgetStore(Path.Combine(tempDir, "timeout-local.json")),
            new BudgetStore(Path.Combine(tempDir, "timeout-cache.json")),
            new DriveTokenStore(
                Path.Combine(tempDir, "timeout-token.bin"),
                new LocalFileKeyTokenProtector(Path.Combine(tempDir, "timeout-token.key"))),
            Path.Combine(tempDir, "timeout-settings.json"));

        failures += Expect(coordinator.SyncTimeout == TimeSpan.FromSeconds(30), "network sync timeout stays 30 seconds");
        failures += Expect(coordinator.InteractiveTimeout == TimeSpan.FromMinutes(5), "interactive browser timeout is five minutes");
        failures += Expect(GoogleOAuthClient.InteractiveTimeout == TimeSpan.FromMinutes(5), "OAuth browser wait is five minutes");

        coordinator.SyncTimeout = TimeSpan.FromMilliseconds(40);
        coordinator.InteractiveTimeout = TimeSpan.FromMilliseconds(250);
        using var sync = coordinator.CreateTimeoutSource();
        using var interactive = coordinator.CreateInteractiveTimeoutSource();
        Thread.Sleep(90);
        failures += Expect(sync.IsCancellationRequested, "short sync timeout cancels network work");
        failures += Expect(!interactive.IsCancellationRequested, "interactive wait is still open after the sync timeout");
        Thread.Sleep(220);
        failures += Expect(interactive.IsCancellationRequested, "interactive wait eventually uses its own timeout");
        return failures;
    }

    private static int VerifyConfiguredWithoutPickerSecrets()
    {
        var failures = 0;
        var previousId = Environment.GetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_ID");
        var previousSecret = Environment.GetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_SECRET");
        try
        {
            Environment.SetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_ID", "desktop-client");
            Environment.SetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_SECRET", "desktop-secret");
            failures += Expect(GoogleDriveBuildConfig.IsConfigured, "Drive sync is configured with only the desktop client ID and secret");
        }
        finally
        {
            Environment.SetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_ID", previousId);
            Environment.SetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_SECRET", previousSecret);
        }

        return failures;
    }

    private static int VerifyChoiceBeforeBrowser()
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

            vm.ConnectGoogleDriveCommand.Execute(null);
            PumpUntilSettled(window);

            failures += Expect(vm.IsDriveChoiceVisible, "Connect Google Drive asks create-or-open before the browser");
            failures += Expect(!vm.IsDriveBusy, "asking create-or-open does not start a busy Google wait");
            failures += Expect(!vm.IsDriveInteractiveWait, "asking create-or-open does not show the browser cancel wait");
            failures += Expect(
                FindVisibleText(window, "Create a new shared file from this computer, or open a budget someone already shared with you. Google sign-in starts after you choose."),
                "choice dialog explains that Google sign-in starts after the choice");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyCancelWaitUi()
    {
        var failures = 0;
        var window = OpenWindow();
        try
        {
            var vm = RequireViewModel(window);
            vm.ShowPreviewDriveInteractiveWait();
            PumpUntilSettled(window);

            failures += Expect(vm.IsDriveInteractiveWait, "interactive Google wait is visible");
            failures += Expect(vm.CancelDriveInteractiveCommand.CanExecute(null), "Cancel is available while waiting for the browser");
            failures += Expect(FindVisibleButton(window, "Cancel Google Drive sign-in"), "Cloud Sync tab shows Cancel while waiting for Google");
            failures += Expect(
                FindVisibleText(window, "Waiting for Google sign-in and file selection. You can cancel if you closed the browser."),
                "Cloud Sync tab explains the browser wait");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static void CloseWithoutRequest(int port)
    {
        using var client = new TcpClient();
        client.Connect("127.0.0.1", port);
    }

    private static void SendRaw(int port, string request)
    {
        using var client = new TcpClient();
        client.Connect("127.0.0.1", port);
        using var stream = client.GetStream();
        var bytes = Encoding.ASCII.GetBytes(request);
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
        var buffer = new byte[1024];
        try
        {
            _ = stream.ReadAtLeast(buffer, 1, throwOnEndOfStream: false);
        }
        catch (IOException)
        {
        }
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

    private static MainWindowViewModel RequireViewModel(MainWindow window)
        => window.DataContext as MainWindowViewModel
            ?? throw new InvalidOperationException("Main window view model missing.");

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

    private static void PumpUntilSettled(MainWindow window)
    {
        for (var i = 0; i < 12; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        window.UpdateLayout();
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
}
