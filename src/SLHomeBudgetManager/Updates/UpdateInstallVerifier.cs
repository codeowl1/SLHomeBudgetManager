using System.ComponentModel;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Data;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Updates;

internal static class UpdateInstallVerifier
{
    private const string InstallerName = "SLHomeBudgetManager-Setup-0.1.10-win-x64.exe";
    private const string InstallerUrl = "https://github.com/codeowl1/SLHomeBudgetManager/releases/download/v0.1.10/" + InstallerName;
    private const string ChecksumsUrl = "https://github.com/codeowl1/SLHomeBudgetManager/releases/download/v0.1.10/SHA256SUMS.txt";
    private const string RedirectInstallerUrl = "https://release-assets.githubusercontent.com/github-production-release-asset/installer";
    private static readonly byte[] InstallerBytes = "sl-home-budget-update-installer"u8.ToArray();

    public static int Run()
    {
        var failures = 0;
        var tempRoot = Path.Combine(Path.GetTempPath(), "slhbm-update-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            })
            .WithInterFont()
            .SetupWithoutStarting();

        using (AppLog.OverrideDirectory(Path.Combine(tempRoot, "logs")))
        {
            try
            {
                failures += VerifyLogRollAndClear(tempRoot);
                failures += VerifySuccessfulInstallRunsFlushOnUiThread(tempRoot);
                failures += VerifyRedirectDownload(tempRoot);
                failures += VerifyHttpFailureMessage(tempRoot);
                failures += VerifyChecksumMismatchMessage(tempRoot);
                failures += VerifyCancelledPromptMessage(tempRoot);
                failures += VerifyLogTabUi();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL update install verifier crashed: " + ex);
                failures++;
            }
        }

        try
        {
            Directory.Delete(tempRoot, recursive: true);
        }
        catch (Exception)
        {
            // Best-effort cleanup of verifier temp files.
        }

        return failures;
    }

    private static int VerifyLogRollAndClear(string tempRoot)
    {
        var failures = 0;
        AppLog.Clear();
        AppLog.Info("first line");
        failures += Expect(AppLog.ReadAll().Contains("first line", StringComparison.Ordinal), "log records an info line");
        failures += Expect(AppLog.ReadAll().Contains("INFO", StringComparison.Ordinal), "log lines include a level");

        var padding = new string('x', 2000);
        for (var i = 0; i < 2000 && !File.Exists(AppLog.PreviousFilePath); i++)
        {
            AppLog.Info(padding);
        }

        AppLog.Info("after roll");
        failures += Expect(File.Exists(AppLog.PreviousFilePath), "log rolls to app.log.1 at about 1 MB");
        failures += Expect(File.Exists(AppLog.FilePath), "log starts a new app.log after rolling");
        failures += Expect(new FileInfo(AppLog.FilePath).Length < AppLog.MaxBytes, "rolled app.log stays under the size cap");
        failures += Expect(AppLog.ReadAll().Contains("after roll", StringComparison.Ordinal), "read includes the current log after rolling");

        AppLog.Clear();
        failures += Expect(string.IsNullOrWhiteSpace(AppLog.ReadAll()), "clear empties the current and previous log files");
        _ = tempRoot;
        return failures;
    }

    private static int VerifySuccessfulInstallRunsFlushOnUiThread(string tempRoot)
    {
        var failures = 0;
        AppLog.Clear();
        var flushOnUiThread = false;
        var started = false;
        var shutdown = false;
        var updateDir = Path.Combine(tempRoot, "success");
        using var client = CreateClient(new ScriptedHandler(HttpStatusCode.OK, mismatchHash: false, redirectInstaller: false));
        using var installer = new UpdateInstaller(
            client,
            ownsClient: false,
            allowInstallOnThisPlatform: true,
            startInstaller: _ =>
            {
                started = true;
                return true;
            },
            shutdownApp: () => shutdown = true,
            updateDirectory: updateDir);

        var result = WaitForInstall(installer.InstallAsync(
            CreateRelease(),
            flushPendingState: () => flushOnUiThread = Dispatcher.UIThread.CheckAccess()));

        failures += Expect(result.Status == UpdateInstallStatus.Succeeded, "successful fake install reports success");
        failures += Expect(flushOnUiThread, "flushPendingState runs on the UI thread");
        failures += Expect(started, "successful fake install starts the installer");
        failures += Expect(shutdown, "successful fake install requests shutdown");
        failures += Expect(AppLog.ReadAll().Contains("Update: starting install", StringComparison.Ordinal), "successful install writes updater steps to the log");
        return failures;
    }

    private static int VerifyRedirectDownload(string tempRoot)
    {
        var failures = 0;
        using var client = CreateClient(new ScriptedHandler(HttpStatusCode.OK, mismatchHash: false, redirectInstaller: true));
        using var installer = new UpdateInstaller(
            client,
            ownsClient: false,
            allowInstallOnThisPlatform: true,
            startInstaller: _ => true,
            shutdownApp: () => { },
            updateDirectory: Path.Combine(tempRoot, "redirect"));

        var result = WaitForInstall(installer.InstallAsync(CreateRelease(), flushPendingState: () => { }));
        failures += Expect(result.Status == UpdateInstallStatus.Succeeded, "installer download follows a release-assets.githubusercontent.com redirect");
        return failures;
    }

    private static int VerifyHttpFailureMessage(string tempRoot)
    {
        var failures = 0;
        AppLog.Clear();
        using var client = CreateClient(new ScriptedHandler(HttpStatusCode.NotFound, mismatchHash: false, redirectInstaller: false));
        using var installer = new UpdateInstaller(
            client,
            ownsClient: false,
            allowInstallOnThisPlatform: true,
            startInstaller: _ => true,
            shutdownApp: () => { },
            updateDirectory: Path.Combine(tempRoot, "http"));

        var result = WaitForInstall(installer.InstallAsync(CreateRelease()));
        failures += Expect(result.Status == UpdateInstallStatus.Failed, "HTTP 404 fails the install");
        failures += Expect(result.Message.Contains("Could not download the installer.", StringComparison.Ordinal), "HTTP failure uses the download message");
        failures += Expect(result.Message.Contains("HTTP 404", StringComparison.Ordinal), "HTTP failure includes the status code");
        failures += Expect(result.Message.Contains("Settings > Log", StringComparison.Ordinal), "HTTP failure points to Settings > Log");
        failures += Expect(AppLog.ReadAll().Contains("ERROR", StringComparison.Ordinal), "HTTP failure is written to the log");
        return failures;
    }

    private static int VerifyChecksumMismatchMessage(string tempRoot)
    {
        var failures = 0;
        using var client = CreateClient(new ScriptedHandler(HttpStatusCode.OK, mismatchHash: true, redirectInstaller: false));
        using var installer = new UpdateInstaller(
            client,
            ownsClient: false,
            allowInstallOnThisPlatform: true,
            startInstaller: _ => true,
            shutdownApp: () => { },
            updateDirectory: Path.Combine(tempRoot, "hash"));

        var result = WaitForInstall(installer.InstallAsync(CreateRelease()));
        failures += Expect(result.Status == UpdateInstallStatus.Failed, "checksum mismatch fails the install");
        failures += Expect(result.Message.Contains(UpdateInstaller.ChecksumMismatchMessage, StringComparison.Ordinal), "checksum mismatch uses the verification message");
        failures += Expect(result.Message.Contains("Settings > Log", StringComparison.Ordinal), "checksum mismatch points to Settings > Log");
        return failures;
    }

    private static int VerifyCancelledPromptMessage(string tempRoot)
    {
        var failures = 0;
        using var client = CreateClient(new ScriptedHandler(HttpStatusCode.OK, mismatchHash: false, redirectInstaller: false));
        using var installer = new UpdateInstaller(
            client,
            ownsClient: false,
            allowInstallOnThisPlatform: true,
            startInstaller: _ => throw new Win32Exception(1223),
            shutdownApp: () => { },
            updateDirectory: Path.Combine(tempRoot, "cancel"));

        var flushOnUiThread = false;
        var result = WaitForInstall(installer.InstallAsync(
            CreateRelease(),
            flushPendingState: () => flushOnUiThread = Dispatcher.UIThread.CheckAccess()));
        failures += Expect(flushOnUiThread, "cancelled install still flushed pending state on the UI thread");
        failures += Expect(result.Status == UpdateInstallStatus.Failed, "cancelled UAC prompt fails the install");
        failures += Expect(
            result.Message.Contains(UpdateInstaller.CancelledAtPromptMessage, StringComparison.Ordinal),
            "Win32Exception 1223 reports that install was cancelled at the Windows prompt");
        return failures;
    }

    private static int VerifyLogTabUi()
    {
        var failures = 0;
        AppLog.Clear();
        AppLog.Info("Update: sample log line for the Settings Log tab");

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
            vm.OpenSettingsCommand.Execute(null);
            vm.SelectLogTabCommand.Execute(null);
            PumpUntilSettled();

            failures += Expect(vm.SettingsLogTab, "Settings Log tab can be selected");
            failures += Expect(!vm.SettingsBackupTab && !vm.SettingsCloudSyncTab, "selecting Log hides the other Settings tabs");
            failures += Expect(vm.LogText.Contains("sample log line", StringComparison.Ordinal), "Log tab shows the current log contents");
            failures += Expect(FindButton(window, "Copy log") is not null, "Log tab shows Copy");
            failures += Expect(FindButton(window, "Save log as file") is not null, "Log tab shows Save as file");
            failures += Expect(FindButton(window, "Clear log") is not null, "Log tab shows Clear log");
            failures += Expect(FindLogBox(window) is not null, "Log tab shows a read-only log view");

            vm.OpenClearLogCommand.Execute(null);
            PumpUntilSettled();
            failures += Expect(vm.IsClearLogConfirmVisible, "Clear log asks for confirmation");
            vm.CancelClearLogCommand.Execute(null);
            PumpUntilSettled();
            failures += Expect(!vm.IsClearLogConfirmVisible, "cancelling Clear log leaves the log in place");
            failures += Expect(AppLog.ReadAll().Contains("sample log line", StringComparison.Ordinal), "cancelled Clear log does not empty the file");

            vm.OpenClearLogCommand.Execute(null);
            vm.ConfirmClearLogCommand.Execute(null);
            PumpUntilSettled();
            failures += Expect(!vm.IsClearLogConfirmVisible, "confirming Clear log closes the confirmation");
            failures += Expect(vm.LogText == "No log entries yet.", "confirming Clear log empties the Log tab");
            failures += Expect(string.IsNullOrWhiteSpace(AppLog.ReadAll()), "confirming Clear log empties the log file");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static UpdateInstallResult WaitForInstall(Task<UpdateInstallResult> task)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("InstallAsync did not finish during verification.");
            }

            Pump();
            Thread.Sleep(5);
        }

        return task.GetAwaiter().GetResult();
    }

    private static HttpClient CreateClient(HttpMessageHandler handler)
        => new(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

    private static GitHubRelease CreateRelease() => new()
    {
        TagName = "v0.1.10",
        Name = "v0.1.10",
        HtmlUrl = "https://github.com/codeowl1/SLHomeBudgetManager/releases/tag/v0.1.10",
        Assets =
        [
            new GitHubReleaseAsset
            {
                Name = InstallerName,
                BrowserDownloadUrl = InstallerUrl
            },
            new GitHubReleaseAsset
            {
                Name = "SHA256SUMS.txt",
                BrowserDownloadUrl = ChecksumsUrl
            }
        ]
    };

    private static Button? FindButton(MainWindow window, string automationName)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Button button
                && button.IsEffectivelyVisible
                && string.Equals(Avalonia.Automation.AutomationProperties.GetName(button), automationName, StringComparison.Ordinal))
            {
                return button;
            }
        }

        return null;
    }

    private static TextBox? FindLogBox(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is TextBox box
                && box.IsEffectivelyVisible
                && box.IsReadOnly
                && string.Equals(Avalonia.Automation.AutomationProperties.GetName(box), "Application log", StringComparison.Ordinal))
            {
                return box;
            }
        }

        return null;
    }

    private static void PumpUntilSettled()
    {
        for (var i = 0; i < 12; i++)
        {
            Pump();
        }
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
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

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly bool _mismatchHash;
        private readonly bool _redirectInstaller;

        public ScriptedHandler(HttpStatusCode statusCode, bool mismatchHash, bool redirectInstaller)
        {
            _statusCode = statusCode;
            _mismatchHash = mismatchHash;
            _redirectInstaller = redirectInstaller;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.AbsoluteUri ?? string.Empty;
            if (_redirectInstaller && string.Equals(url, InstallerUrl, StringComparison.Ordinal))
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Redirect)
                {
                    Headers = { Location = new Uri(RedirectInstallerUrl) }
                };
                return Task.FromResult(redirect);
            }

            if (_statusCode != HttpStatusCode.OK)
            {
                return Task.FromResult(new HttpResponseMessage(_statusCode)
                {
                    Content = new StringContent("missing")
                });
            }

            if (url.Contains("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            {
                var hash = _mismatchHash
                    ? new string('0', 64)
                    : Convert.ToHexString(SHA256.HashData(InstallerBytes)).ToLowerInvariant();
                var body = hash + "  " + InstallerName + "\n";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body)
                });
            }

            var content = new ByteArrayContent(InstallerBytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = content
            });
        }
    }
}
