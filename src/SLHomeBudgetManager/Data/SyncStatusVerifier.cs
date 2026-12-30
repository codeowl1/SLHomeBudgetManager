using System.Net;
using System.Net.Http.Headers;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.Sync;
using SLHomeBudgetManager.Sync.Drive;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Data;

internal static class SyncStatusVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-sync-status-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();

        using (AppLog.OverrideDirectory(Path.Combine(tempDir, "logs")))
        {
            try
            {
                failures += VerifyDismissSaveAndSyncNow(tempDir);
                failures += VerifyFailedPushEndsOffline(tempDir);
                failures += VerifyUploadRequestShape();
                failures += VerifyConcurrentCacheSaves(tempDir);
                failures += VerifyLogSaveIncludesRolledFile(tempDir);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL sync status verifier crashed: " + ex);
                failures++;
            }
        }

        try { Directory.Delete(tempDir, true); } catch (IOException) { }

        if (failures == 0)
        {
            Console.WriteLine("Sync status verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " sync status verification check(s) failed.");
        return 1;
    }

    private static int VerifyDismissSaveAndSyncNow(string tempDir)
    {
        var failures = 0;
        AppLog.Clear();
        var setup = CreateConnected(tempDir, "dismiss");
        var vm = new MainWindowViewModel(setup.Archive, setup.LocalStore, checkForUpdatesOnStartup: false, setup.Coordinator);
        var window = new MainWindow { DataContext = vm, Width = 1440, Height = 980 };
        window.Show();
        PumpUntilIdle(800);

        failures += Expect(IsSettledStatus(vm.DriveStatusText), "launch sync ends with a settled status");
        failures += Expect(vm.DriveStatusText != "Syncing…", "launch sync does not stay on Syncing");

        vm.DismissSampleDataCommand.Execute(null);
        vm.FlushPendingDriveSaveAsync().GetAwaiter().GetResult();
        PumpUntilIdle(200);
        failures += Expect(!vm.Archive.ActiveSnapshot.IsSampleData, "dismiss clears the sample-data flag");
        failures += Expect(IsSettledStatus(vm.DriveStatusText), "dismiss save ends with a settled status");
        failures += Expect(vm.DriveStatusText != "Syncing…", "dismiss save does not leave the sidebar stuck on Syncing");
        failures += Expect(setup.Coordinator.Status != DriveSyncStatus.Syncing, "dismiss save leaves the coordinator out of Syncing");

        vm.SyncNowAsync().GetAwaiter().GetResult();
        PumpUntilIdle(200);
        failures += Expect(IsSettledStatus(vm.DriveStatusText), "Sync now ends with a settled status");
        failures += Expect(vm.DriveStatusText != "Syncing…", "Sync now does not leave the sidebar stuck on Syncing");
        failures += Expect(AppLog.ReadAll().Contains("Drive sync: starting save.", StringComparison.Ordinal), "save logs a start line");
        failures += Expect(AppLog.ReadAll().Contains("Drive sync: finished save", StringComparison.Ordinal), "save logs an end line");
        window.Close();
        return failures;
    }

    private static int VerifyFailedPushEndsOffline(string tempDir)
    {
        var failures = 0;
        var setup = CreateConnected(tempDir, "offline");
        var vm = new MainWindowViewModel(setup.Archive, setup.LocalStore, checkForUpdatesOnStartup: false, setup.Coordinator);
        var window = new MainWindow { DataContext = vm, Width = 1440, Height = 980 };
        window.Show();
        PumpUntilIdle(800);

        setup.Transport.Online = false;
        vm.DismissSampleDataCommand.Execute(null);
        vm.FlushPendingDriveSaveAsync().GetAwaiter().GetResult();
        PumpUntilIdle(200);
        failures += Expect(vm.DriveStatusText is "Offline" or "Error", "failing push ends as Offline or Error");
        failures += Expect(vm.DriveStatusText != "Syncing…", "failing push does not leave the sidebar stuck on Syncing");
        failures += Expect(setup.Coordinator.Status is DriveSyncStatus.Offline or DriveSyncStatus.Error, "failing push leaves the coordinator Offline or Error");

        vm.SyncNowAsync().GetAwaiter().GetResult();
        PumpUntilIdle(200);
        failures += Expect(vm.DriveStatusText != "Syncing…", "Sync now after a failing push does not stay on Syncing");
        window.Close();
        return failures;
    }

    private static int VerifyUploadRequestShape()
    {
        var failures = 0;
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
        var client = new GoogleDriveClient(http, _ => Task.FromResult("token"));
        var metadata = client.UploadAsync("file-1", "{\"ok\":true}", "abc123", CancellationToken.None).GetAwaiter().GetResult();
        failures += Expect(handler.LastRequest is not null, "upload sends an HTTP request");
        if (handler.LastRequest is null)
        {
            return failures;
        }

        failures += Expect(handler.LastRequest.Method == HttpMethod.Patch, "upload uses PATCH");
        failures += Expect(handler.LastRequest.RequestUri?.Query.Contains("uploadType=media", StringComparison.Ordinal) == true, "upload uses uploadType=media");
        failures += Expect(handler.LastRequest.Version == HttpVersion.Version11, "upload uses HTTP/1.1");
        failures += Expect(handler.LastRequest.Headers.ExpectContinue != true, "upload does not send Expect: 100-continue");
        failures += Expect(!handler.LastRequest.Headers.Contains("If-Match"), "upload skips If-Match when the stored value is not an HTTP ETag");
        failures += Expect(handler.LastRequest.Content?.Headers.ContentLength > 0, "upload sets Content-Length");
        failures += Expect(handler.LastBody == "{\"ok\":true}", "upload sends the JSON body from the start of the buffer");
        failures += Expect(metadata.Id == "file-1", "upload reads the returned file id");

        handler.Reset();
        client.UploadAsync("file-1", "{\"ok\":true}", "\"etag-9\"", CancellationToken.None).GetAwaiter().GetResult();
        failures += Expect(handler.LastRequest?.Headers.IfMatch.ToString().Contains("etag-9", StringComparison.Ordinal) == true, "upload sends If-Match for a quoted HTTP ETag");
        return failures;
    }

    private static int VerifyConcurrentCacheSaves(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "concurrent-cache.json");
        var store = new BudgetStore(path);
        var archive = SampleBudget.CreateArchive();
        var errors = 0;
        Parallel.For(0, 12, _ =>
        {
            try
            {
                store.Save(archive, stampLocalEdits: false);
            }
            catch (IOException)
            {
                Interlocked.Increment(ref errors);
            }
        });
        failures += Expect(errors == 0, "concurrent cache saves do not collide on a shared temp file");
        failures += Expect(File.Exists(path), "concurrent cache saves leave the cache file in place");
        failures += Expect(!File.Exists(path + ".tmp"), "cache saves do not leave the old shared .tmp file behind");
        return failures;
    }

    private static int VerifyLogSaveIncludesRolledFile(string tempDir)
    {
        var failures = 0;
        var logDir = Path.Combine(tempDir, "save-log");
        Directory.CreateDirectory(logDir);
        using (AppLog.OverrideDirectory(logDir))
        {
            File.WriteAllText(AppLog.PreviousFilePath, "older rolled line" + Environment.NewLine);
            File.WriteAllText(AppLog.FilePath, "newer current line" + Environment.NewLine);
            var text = AppLog.ReadAll();
            var older = text.IndexOf("older rolled line", StringComparison.Ordinal);
            var newer = text.IndexOf("newer current line", StringComparison.Ordinal);
            failures += Expect(older >= 0 && newer > older, "saved log text keeps the rolled file first");
            failures += Expect(
                AppLog.SuggestedSaveFileName(new DateTime(2026, 12, 30, 17, 57, 0)) == "SLHomeBudgetManager-log-2026-12-30-1757.txt",
                "log save uses the dated default file name");
        }

        return failures;
    }

    private static ConnectedSetup CreateConnected(string tempDir, string name)
    {
        var localStore = new BudgetStore(Path.Combine(tempDir, name + "-local.json"));
        var cacheStore = new BudgetStore(Path.Combine(tempDir, name + "-cache.json"));
        var archive = localStore.LoadOrSeed();
        cacheStore.Save(archive, stampLocalEdits: false);
        var transport = new InMemoryDriveTransport();
        var coordinator = new DriveSyncCoordinator(
            localStore,
            cacheStore,
            new DriveTokenStore(Path.Combine(tempDir, name + "-token.bin"), new LocalFileKeyTokenProtector(Path.Combine(tempDir, name + "-token.key"))),
            Path.Combine(tempDir, name + "-settings.json"));
        coordinator.AttachTransport(transport, "refresh-token", "scotty@example.com");
        coordinator.CreateSharedBudgetAsync(archive, CancellationToken.None).GetAwaiter().GetResult();
        return new ConnectedSetup(coordinator, localStore, transport, archive);
    }

    private static bool IsSettledStatus(string status)
        => status.StartsWith("Last synced ", StringComparison.Ordinal)
            || status is "Synced" or "Offline" or "Error" or "Reconnect";

    private static void PumpUntilIdle(int milliseconds)
    {
        var until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < until)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(20);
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

    private sealed record ConnectedSetup(
        DriveSyncCoordinator Coordinator,
        BudgetStore LocalStore,
        InMemoryDriveTransport Transport,
        BudgetArchive Archive);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        public string LastBody { get; private set; } = string.Empty;

        public void Reset()
        {
            LastRequest = null;
            LastBody = string.Empty;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastBody = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"id\":\"file-1\",\"name\":\"budget.json\",\"mimeType\":\"application/json\",\"version\":\"2\"}")
            };
            response.Headers.ETag = new EntityTagHeaderValue("\"etag-2\"");
            return response;
        }
    }
}
