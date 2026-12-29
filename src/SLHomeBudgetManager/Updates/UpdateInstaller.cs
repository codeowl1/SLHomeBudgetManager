using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using SLHomeBudgetManager.Data;

namespace SLHomeBudgetManager.Updates;

internal enum UpdateInstallStatus
{
    Succeeded,
    FallbackToReleasePage,
    Failed
}

internal sealed class UpdateInstallResult
{
    public required UpdateInstallStatus Status { get; init; }

    public required string Message { get; init; }
}

internal sealed class UpdateInstaller : IDisposable
{
    public const string LogHint = " See Settings > Log.";
    public const string DownloadFailedMessage = "Could not download the installer.";
    public const string ChecksumMismatchMessage = "The downloaded installer failed SHA-256 verification.";
    public const string SaveFailedMessage = "Could not save the update data.";
    public const string CancelledAtPromptMessage = "Install was cancelled at the Windows prompt.";
    public const string InstallerBlockedMessage = "The installer was blocked or cancelled.";
    public const string CouldNotStartMessage = "Could not start the installer.";
    public const string GenericFailureMessage = "The update could not be installed.";
    public const string DownloadCancelledMessage = "The update download was cancelled.";

    private const int ErrorCancelled = 1223;
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(2);
    private const int MaxRedirects = 5;

    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;
    private readonly bool _allowInstallOnThisPlatform;
    private readonly Func<string, bool>? _startInstaller;
    private readonly Action? _shutdownApp;
    private readonly string? _updateDirectory;

    public UpdateInstaller()
        : this(CreateClient(AppVersion.Format(AppVersion.Current)), ownsClient: true)
    {
    }

    internal UpdateInstaller(HttpClient httpClient, bool ownsClient = false)
        : this(httpClient, ownsClient, allowInstallOnThisPlatform: false, startInstaller: null, shutdownApp: null, updateDirectory: null)
    {
    }

    internal UpdateInstaller(
        HttpClient httpClient,
        bool ownsClient,
        bool allowInstallOnThisPlatform,
        Func<string, bool>? startInstaller,
        Action? shutdownApp,
        string? updateDirectory)
    {
        _httpClient = httpClient;
        _ownsClient = ownsClient;
        _allowInstallOnThisPlatform = allowInstallOnThisPlatform;
        _startInstaller = startInstaller;
        _shutdownApp = shutdownApp;
        _updateDirectory = updateDirectory;
    }

    public async Task<UpdateInstallResult> InstallAsync(
        GitHubRelease release,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default,
        Action? flushPendingState = null)
    {
        if (!OperatingSystem.IsWindows() && !_allowInstallOnThisPlatform)
        {
            return Fallback("Windows installer required. Opening the release page.");
        }

        var selected = ReleaseAssetSelector.Select(release);
        if (selected.Installer is null || string.IsNullOrWhiteSpace(selected.Installer.Name))
        {
            return Fallback("Windows installer is missing. Opening the release page.");
        }

        if (selected.Checksums is null)
        {
            return Fail("SHA256SUMS.txt is missing from this release.");
        }

        var installerName = Path.GetFileName(selected.Installer.Name);
        var installerUrl = selected.Installer.BrowserDownloadUrl;
        var checksumsUrl = selected.Checksums.BrowserDownloadUrl;
        if (!ReleaseAssetSelector.IsAllowedDownloadUrl(installerUrl)
            || !ReleaseAssetSelector.IsAllowedDownloadUrl(checksumsUrl))
        {
            return Fail("The release download URL is not a trusted GitHub HTTPS address.");
        }

        var updateDir = _updateDirectory ?? Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-Updates");
        var installerPath = Path.Combine(updateDir, installerName);
        AppLog.Info("Update: starting install of " + installerName);

        try
        {
            try
            {
                Directory.CreateDirectory(updateDir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Error("Update: could not create the update folder.", ex);
                return Fail(SaveFailedMessage);
            }

            ReportProgress(progress, "Downloading…");
            AppLog.Info("Update: downloading installer.");
            try
            {
                await DownloadFileAsync(installerUrl!, installerPath, progress, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                TryDelete(installerPath);
                AppLog.Error("Update: installer download failed.", ex);
                return Fail(FormatDownloadFailure(ex));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TryDelete(installerPath);
                AppLog.Error("Update: could not save the installer.", ex);
                return Fail(SaveFailedMessage);
            }

            ReportProgress(progress, "Verifying download…");
            AppLog.Info("Update: verifying download.");
            string sumsText;
            try
            {
                sumsText = await DownloadTextAsync(checksumsUrl!, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                TryDelete(installerPath);
                AppLog.Error("Update: checksum download failed.", ex);
                return Fail(FormatDownloadFailure(ex));
            }

            if (!ReleaseAssetSelector.TryGetExpectedHash(sumsText, installerName, out var expectedHash)
                || !ReleaseAssetSelector.FileMatchesHash(installerPath, expectedHash))
            {
                TryDelete(installerPath);
                AppLog.Error("Update: SHA-256 verification failed for " + installerName);
                return Fail(ChecksumMismatchMessage);
            }

            ReportProgress(progress, "Starting installer…");
            AppLog.Info("Update: flushing pending budget data on the UI thread.");
            if (flushPendingState is not null)
            {
                await RunOnUiThreadAsync(flushPendingState).ConfigureAwait(false);
            }

            AppLog.Info("Update: starting installer.");
            bool started;
            try
            {
                started = StartInstaller(installerPath);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
            {
                AppLog.Error("Update: installer was cancelled at the Windows prompt.", ex);
                return Fail(CancelledAtPromptMessage);
            }
            catch (Win32Exception ex)
            {
                AppLog.Error("Update: installer was blocked or could not start.", ex);
                return Fail(InstallerBlockedMessage);
            }

            if (!started)
            {
                AppLog.Error("Update: Process.Start returned no process for the installer.");
                return Fail(CouldNotStartMessage);
            }

            ShutdownApp();
            AppLog.Info("Update: installer started; shutting down.");
            return new UpdateInstallResult
            {
                Status = UpdateInstallStatus.Succeeded,
                Message = "Starting installer…"
            };
        }
        catch (OperationCanceledException ex)
        {
            TryDelete(installerPath);
            if (cancellationToken.IsCancellationRequested)
            {
                AppLog.Error("Update: download was cancelled.", ex);
                return Fail(DownloadCancelledMessage);
            }

            AppLog.Error("Update: download timed out.", ex);
            return Fail(DownloadFailedMessage);
        }
        catch (Exception ex)
        {
            TryDelete(installerPath);
            AppLog.Error("Update: install failed.", ex);
            return Fail(GenericFailureMessage);
        }
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _httpClient.Dispose();
        }
    }

    internal static string WithLogHint(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Contains("Settings > Log", StringComparison.Ordinal))
        {
            return message;
        }

        return message.TrimEnd() + LogHint;
    }

    private async Task DownloadFileAsync(
        string url,
        string destinationPath,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        using var response = await SendValidatedAsync(url, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                "The installer download failed with HTTP " + (int)response.StatusCode + ".",
                inner: null,
                statusCode: response.StatusCode);
        }

        var total = response.Content.Headers.ContentLength;
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var output = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);

        var buffer = new byte[81920];
        long readTotal = 0;
        int lastPercent = -1;
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            readTotal += read;
            if (total is > 0)
            {
                var percent = (int)Math.Clamp(readTotal * 100 / total.Value, 0, 100);
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    ReportProgress(progress, "Downloading… " + percent + "%");
                }
            }
        }
    }

    private async Task<string> DownloadTextAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await SendValidatedAsync(url, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                "The checksum download failed with HTTP " + (int)response.StatusCode + ".",
                inner: null,
                statusCode: response.StatusCode);
        }

        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendValidatedAsync(string url, CancellationToken cancellationToken)
    {
        var current = url;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!ReleaseAssetSelector.IsAllowedDownloadUrl(current))
            {
                throw new HttpRequestException("The download redirected to an untrusted address.");
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            if (!IsRedirect(response.StatusCode))
            {
                return response;
            }

            var location = response.Headers.Location;
            response.Dispose();
            if (location is null)
            {
                throw new HttpRequestException("The download redirect was missing a Location header.");
            }

            current = location.IsAbsoluteUri
                ? location.AbsoluteUri
                : new Uri(new Uri(current), location).AbsoluteUri;
        }

        throw new HttpRequestException("The download redirected too many times.");
    }

    private static bool IsRedirect(HttpStatusCode statusCode)
        => statusCode is HttpStatusCode.Moved
            or HttpStatusCode.Redirect
            or HttpStatusCode.RedirectMethod
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    private bool StartInstaller(string installerPath)
    {
        if (_startInstaller is not null)
        {
            return _startInstaller(installerPath);
        }

        var started = Process.Start(new ProcessStartInfo(installerPath)
        {
            UseShellExecute = true
        });
        return started is not null;
    }

    private void ShutdownApp()
    {
        if (_shutdownApp is not null)
        {
            _shutdownApp();
            return;
        }

        void ShutdownCore()
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Shutdown();
                return;
            }

            Environment.Exit(0);
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            ShutdownCore();
            return;
        }

        Dispatcher.UIThread.Invoke(ShutdownCore);
    }

    private static void ReportProgress(IProgress<string>? progress, string text)
    {
        if (progress is null)
        {
            return;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            progress.Report(text);
            return;
        }

        Dispatcher.UIThread.Post(() => progress.Report(text));
    }

    private static async Task RunOnUiThreadAsync(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(action);
    }

    private static string FormatDownloadFailure(HttpRequestException exception)
    {
        if (exception.StatusCode is { } status)
        {
            return DownloadFailedMessage + " HTTP " + (int)status + ".";
        }

        return DownloadFailedMessage + " Check the network connection.";
    }

    private static UpdateInstallResult Fallback(string message) => new()
    {
        Status = UpdateInstallStatus.FallbackToReleasePage,
        Message = message
    };

    private static UpdateInstallResult Fail(string message) => new()
    {
        Status = UpdateInstallStatus.Failed,
        Message = WithLogHint(message)
    };

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
            // Best-effort cleanup after a failed download or hash check.
        }
    }

    private static HttpClient CreateClient(string version)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false
        };
        var client = new HttpClient(handler)
        {
            Timeout = DownloadTimeout
        };
        client.DefaultRequestHeaders.UserAgent.Clear();
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SLHomeBudgetManager", version));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
        return client;
    }
}
