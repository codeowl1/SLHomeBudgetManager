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

internal sealed class GoogleOAuthClient : IDisposable
{
    public const string DriveFileScope = "https://www.googleapis.com/auth/drive.file";
    public const string Scope = "openid email " + DriveFileScope;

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
        if (!GoogleDriveBuildConfig.IsConfigured)
        {
            throw new InvalidOperationException("Google Drive sync isn't configured in this build.");
        }

        using var server = new LoopbackServer();
        var verifier = Pkce.CreateVerifier();
        var challenge = Pkce.CreateChallenge(verifier);
        var state = Pkce.CreateState();
        var redirect = server.Origin + "/";
        var authUrl = "https://accounts.google.com/o/oauth2/v2/auth"
            + "?client_id=" + Uri.EscapeDataString(GoogleDriveBuildConfig.ClientId)
            + "&redirect_uri=" + Uri.EscapeDataString(redirect)
            + "&response_type=code"
            + "&scope=" + Uri.EscapeDataString(Scope)
            + "&code_challenge=" + Uri.EscapeDataString(challenge)
            + "&code_challenge_method=S256"
            + "&state=" + Uri.EscapeDataString(state)
            + "&access_type=offline"
            + "&prompt=consent";

        BrowserLauncher.Open(authUrl);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        using var request = await server.WaitForRequestAsync(timeout.Token).ConfigureAwait(false);
        var error = request.QueryValue("error");
        var code = request.QueryValue("code");
        var returnedState = request.QueryValue("state");
        if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(code) || !string.Equals(returnedState, state, StringComparison.Ordinal))
        {
            await request.WriteHtmlAsync(ClosePage("Google sign-in was cancelled or failed. You can close this tab.")).ConfigureAwait(false);
            throw new InvalidOperationException("Google sign-in was cancelled or failed.");
        }

        await request.WriteHtmlAsync(ClosePage("SL Home Budget Manager is connected. You can close this tab.")).ConfigureAwait(false);
        var tokens = await ExchangeCodeAsync(code, verifier, redirect, timeout.Token).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(tokens.AccessToken) || string.IsNullOrWhiteSpace(tokens.RefreshToken))
        {
            throw new InvalidOperationException("Google did not return a refresh token.");
        }

        var email = ReadEmail(tokens.IdToken) ?? await FetchEmailAsync(tokens.AccessToken, timeout.Token).ConfigureAwait(false);
        return new GoogleOAuthSession
        {
            AccessToken = tokens.AccessToken,
            RefreshToken = tokens.RefreshToken,
            Email = email
        };
    }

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

    private async Task<string?> FetchEmailAsync(string accessToken, CancellationToken cancellationToken)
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
