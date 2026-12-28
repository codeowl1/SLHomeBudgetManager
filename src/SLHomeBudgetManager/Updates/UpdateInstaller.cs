using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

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
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(2);
    private const int MaxRedirects = 5;

    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;

    public UpdateInstaller()
        : this(CreateClient(AppVersion.Format(AppVersion.Current)), ownsClient: true)
    {
    }

    internal UpdateInstaller(HttpClient httpClient, bool ownsClient = false)
    {
        _httpClient = httpClient;
        _ownsClient = ownsClient;
    }

    public async Task<UpdateInstallResult> InstallAsync(
        GitHubRelease release,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default,
        Action? flushPendingState = null)
    {
        if (!OperatingSystem.IsWindows())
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

        var updateDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-Updates");
        Directory.CreateDirectory(updateDir);
        var installerPath = Path.Combine(updateDir, installerName);

        try
        {
            progress?.Report("Downloading…");
            await DownloadFileAsync(installerUrl!, installerPath, progress, cancellationToken).ConfigureAwait(false);

            progress?.Report("Verifying download…");
            var sumsText = await DownloadTextAsync(checksumsUrl!, cancellationToken).ConfigureAwait(false);
            if (!ReleaseAssetSelector.TryGetExpectedHash(sumsText, installerName, out var expectedHash)
                || !ReleaseAssetSelector.FileMatchesHash(installerPath, expectedHash))
            {
                TryDelete(installerPath);
                return Fail("The downloaded installer failed SHA-256 verification.");
            }

            progress?.Report("Starting installer…");
            flushPendingState?.Invoke();
            var started = Process.Start(new ProcessStartInfo(installerPath)
            {
                UseShellExecute = true
            });
            if (started is null)
            {
                return Fail("Could not start the downloaded installer.");
            }

            ShutdownApp();
            return new UpdateInstallResult
            {
                Status = UpdateInstallStatus.Succeeded,
                Message = "Starting installer…"
            };
        }
        catch (OperationCanceledException)
        {
            TryDelete(installerPath);
            return Fail("The update download was cancelled.");
        }
        catch (Exception)
        {
            TryDelete(installerPath);
            return Fail("Could not download or verify the installer.");
        }
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _httpClient.Dispose();
        }
    }

    private async Task DownloadFileAsync(
        string url,
        string destinationPath,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        using var response = await SendValidatedAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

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
                    progress?.Report("Downloading… " + percent + "%");
                }
            }
        }
    }

    private async Task<string> DownloadTextAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await SendValidatedAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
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

    private static void ShutdownApp()
    {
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

    private static UpdateInstallResult Fallback(string message) => new()
    {
        Status = UpdateInstallStatus.FallbackToReleasePage,
        Message = message
    };

    private static UpdateInstallResult Fail(string message) => new()
    {
        Status = UpdateInstallStatus.Failed,
        Message = message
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
