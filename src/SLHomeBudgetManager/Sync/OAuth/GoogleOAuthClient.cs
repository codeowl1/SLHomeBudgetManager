using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SLHomeBudgetManager.Updates;

namespace SLHomeBudgetManager.Sync.OAuth;

internal sealed class GoogleOAuthSession
{
    public required string AccessToken { get; init; }

    public required string RefreshToken { get; init; }

    public string? Email { get; init; }
}

internal sealed class GoogleOAuthPickResult
{
    public required GoogleOAuthSession Session { get; init; }

    public required string FileId { get; init; }
}

internal sealed class GoogleOAuthClient : IDisposable
{
    public const string DriveFileScope = "https://www.googleapis.com/auth/drive.file";
    public const string Scope = GoogleOAuthProtocol.ConnectScope;
    internal static readonly TimeSpan InteractiveTimeout = TimeSpan.FromMinutes(5);

    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;

    public GoogleOAuthClient()
        : this(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, ownsClient: true)
    {
    }

    internal GoogleOAuthClient(HttpClient httpClient, bool ownsClient = false)
    {
        _httpClient = httpClient;
        _ownsClient = ownsClient;
    }

    public async Task<GoogleOAuthSession> ConnectAsync(CancellationToken cancellationToken)
    {
        var result = await AuthorizeAsync(picker: false, cancellationToken).ConfigureAwait(false);
        return result.Session;
    }

    public Task<GoogleOAuthPickResult> PickSharedFileAsync(CancellationToken cancellationToken)
        => AuthorizeAsync(picker: true, cancellationToken);

    public async Task<string> RefreshAccessTokenAsync(string refreshToken, CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = GoogleDriveBuildConfig.ClientId,
            ["client_secret"] = GoogleDriveBuildConfig.ClientSecret,
            ["refresh_token"] = refreshToken,
            ["grant_type"] = "refresh_token"
        });
        using var response = await _httpClient.PostAsync("https://oauth2.googleapis.com/token", content, cancellationToken).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var tokens = JsonSerializer.Deserialize(json, GoogleDriveJsonContext.Default.GoogleTokenResponse);
        if (tokens is null || string.IsNullOrWhiteSpace(tokens.AccessToken))
        {
            throw new InvalidOperationException("Could not refresh the Google Drive session.");
        }

        return tokens.AccessToken;
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _httpClient.Dispose();
        }
    }

    private async Task<GoogleOAuthPickResult> AuthorizeAsync(bool picker, CancellationToken cancellationToken)
    {
        if (!GoogleDriveBuildConfig.IsConfigured)
        {
            throw new InvalidOperationException("Google Drive sync isn't configured in this build.");
        }

        using var server = new LoopbackServer();
        var verifier = Pkce.CreateVerifier();
        var challenge = Pkce.CreateChallenge(verifier);
        var state = Pkce.CreateState();
        var redirect = server.Origin + "/";
        var authUrl = picker
            ? GoogleOAuthProtocol.CreatePickerAuthorizeUrl(GoogleDriveBuildConfig.ClientId, redirect, challenge, state)
            : GoogleOAuthProtocol.CreateConnectAuthorizeUrl(GoogleDriveBuildConfig.ClientId, redirect, challenge, state);

        BrowserLauncher.Open(authUrl);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(InteractiveTimeout);
        var callback = await WaitForCallbackAsync(server, state, picker, timeout.Token).ConfigureAwait(false);
        using var network = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        network.CancelAfter(TimeSpan.FromSeconds(30));
        var tokens = await ExchangeCodeAsync(callback.Code!, verifier, redirect, network.Token).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(tokens.AccessToken) || string.IsNullOrWhiteSpace(tokens.RefreshToken))
        {
            throw new InvalidOperationException("Google did not return a refresh token.");
        }

        var email = ReadEmail(tokens.IdToken)
            ?? await FetchEmailAsync(tokens.AccessToken, network.Token).ConfigureAwait(false);
        var session = new GoogleOAuthSession
        {
            AccessToken = tokens.AccessToken,
            RefreshToken = tokens.RefreshToken,
            Email = email
        };
        return new GoogleOAuthPickResult
        {
            Session = session,
            FileId = callback.FileId ?? string.Empty
        };
    }

    internal static async Task<GoogleOAuthCallbackResult> WaitForCallbackAsync(
        LoopbackServer server,
        string expectedState,
        bool requirePickedFile,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            LoopbackRequest? request;
            try
            {
                request = await server.TryWaitForRequestAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (IOException)
            {
                continue;
            }

            if (request is null)
            {
                continue;
            }

            using (request)
            {
                if (!GoogleOAuthProtocol.LooksLikeCallback(request.Path, request.Query))
                {
                    await request.WriteHtmlAsync("<p>Not found.</p>", 404).ConfigureAwait(false);
                    continue;
                }

                var parsed = GoogleOAuthProtocol.ParseCallback(request.Query);
                var result = GoogleOAuthProtocol.Evaluate(parsed, expectedState, requirePickedFile);
                if (result.Kind == GoogleOAuthCallbackKind.Ignore)
                {
                    await request.WriteHtmlAsync("<p>Waiting for Google sign-in.</p>").ConfigureAwait(false);
                    continue;
                }

                if (result.Kind != GoogleOAuthCallbackKind.Success)
                {
                    await request.WriteHtmlAsync(ClosePage(result.Message + " You can close this tab.")).ConfigureAwait(false);
                    throw new InvalidOperationException(result.Message);
                }

                await request.WriteHtmlAsync(ClosePage(
                    requirePickedFile
                        ? "Budget selected. You can close this tab."
                        : "SL Home Budget Manager is connected. You can close this tab.")).ConfigureAwait(false);
                return result;
            }
        }
    }

    private async Task<GoogleTokenResponse> ExchangeCodeAsync(
        string code,
        string verifier,
        string redirect,
        CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = GoogleDriveBuildConfig.ClientId,
            ["client_secret"] = GoogleDriveBuildConfig.ClientSecret,
            ["code"] = code,
            ["code_verifier"] = verifier,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = redirect
        });
        using var response = await _httpClient.PostAsync("https://oauth2.googleapis.com/token", content, cancellationToken).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize(json, GoogleDriveJsonContext.Default.GoogleTokenResponse)
            ?? new GoogleTokenResponse();
    }

    internal async Task<string?> FetchEmailAsync(string accessToken, CancellationToken cancellationToken)
    {
        var userInfo = await FetchUserInfoEmailAsync(accessToken, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(userInfo))
        {
            return userInfo;
        }

        return await FetchDriveEmailAsync(accessToken, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string?> FetchUserInfoEmailAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/oauth2/v2/userinfo");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize(json, GoogleDriveJsonContext.Default.GoogleUserInfo)?.Email;
    }

    private async Task<string?> FetchDriveEmailAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "https://www.googleapis.com/drive/v3/about?fields=user(emailAddress,displayName)");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize(json, GoogleDriveJsonContext.Default.DriveAboutResponse)?.User?.EmailAddress;
    }

    private static string? ReadEmail(string? idToken)
    {
        if (string.IsNullOrWhiteSpace(idToken))
        {
            return null;
        }

        var parts = idToken.Split('.');
        if (parts.Length < 2)
        {
            return null;
        }

        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            switch (payload.Length % 4)
            {
                case 2:
                    payload += "==";
                    break;
                case 3:
                    payload += "=";
                    break;
            }

            var json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
            return JsonSerializer.Deserialize(json, GoogleDriveJsonContext.Default.GoogleUserInfo)?.Email;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string ClosePage(string message)
        => "<!doctype html><html><body style=\"font-family:sans-serif;padding:32px\"><p>"
            + message
            + "</p></body></html>";
}
