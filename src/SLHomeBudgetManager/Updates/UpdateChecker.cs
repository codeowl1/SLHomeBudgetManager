using System.Net.Http.Headers;
using System.Text.Json;

namespace SLHomeBudgetManager.Updates;

internal enum UpdateCheckStatus
{
    Unavailable,
    UpToDate,
    UpdateAvailable
}

internal sealed class UpdateCheckResult
{
    public required UpdateCheckStatus Status { get; init; }

    public GitHubRelease? Release { get; init; }

    public Version? LatestVersion { get; init; }

    public string? LatestDisplay { get; init; }
}

internal sealed class UpdateChecker : IDisposable
{
    public const string LatestReleaseUrl = "https://api.github.com/repos/codeowl1/SLHomeBudgetManager/releases/latest";

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(8);

    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;

    public UpdateChecker()
        : this(CreateClient(AppVersion.Format(AppVersion.Current)), ownsClient: true)
    {
    }

    internal UpdateChecker(HttpClient httpClient, bool ownsClient = false)
    {
        _httpClient = httpClient;
        _ownsClient = ownsClient;
    }

    public static GitHubRelease? ParseReleaseJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        return JsonSerializer.Deserialize(json, GitHubReleaseJsonContext.Default.GitHubRelease);
    }

    public static UpdateCheckResult Evaluate(GitHubRelease? release, Version currentVersion)
    {
        if (release is null || !VersionParser.TryParse(release.TagName, out var latest))
        {
            return new UpdateCheckResult { Status = UpdateCheckStatus.Unavailable };
        }

        if (VersionParser.IsNewer(latest, currentVersion))
        {
            return new UpdateCheckResult
            {
                Status = UpdateCheckStatus.UpdateAvailable,
                Release = release,
                LatestVersion = latest,
                LatestDisplay = "v" + AppVersion.Format(latest)
            };
        }

        return new UpdateCheckResult
        {
            Status = UpdateCheckStatus.UpToDate,
            Release = release,
            LatestVersion = latest,
            LatestDisplay = "v" + AppVersion.Format(latest)
        };
    }

    public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult { Status = UpdateCheckStatus.Unavailable };
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return Evaluate(ParseReleaseJson(json), AppVersion.Current);
        }
        catch (OperationCanceledException)
        {
            return new UpdateCheckResult { Status = UpdateCheckStatus.Unavailable };
        }
        catch (HttpRequestException)
        {
            return new UpdateCheckResult { Status = UpdateCheckStatus.Unavailable };
        }
        catch (JsonException)
        {
            return new UpdateCheckResult { Status = UpdateCheckStatus.Unavailable };
        }
        catch (IOException)
        {
            return new UpdateCheckResult { Status = UpdateCheckStatus.Unavailable };
        }
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _httpClient.Dispose();
        }
    }

    private static HttpClient CreateClient(string version)
    {
        var client = new HttpClient
        {
            Timeout = DefaultTimeout
        };
        client.DefaultRequestHeaders.UserAgent.Clear();
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SLHomeBudgetManager", version));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        return client;
    }
}
