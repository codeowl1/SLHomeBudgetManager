namespace SLHomeBudgetManager.Sync.OAuth;

internal enum GoogleOAuthCallbackKind
{
    Ignore,
    Success,
    Cancelled,
    StateMismatch,
    MissingCode,
    MissingPickedFile
}

internal readonly record struct GoogleOAuthCallback(
    string? Code,
    string? Error,
    string? State,
    string? PickedFileIds);

internal readonly record struct GoogleOAuthCallbackResult(
    GoogleOAuthCallbackKind Kind,
    string? Code,
    string? FileId,
    string Message);

internal static class GoogleOAuthProtocol
{
    public const string ConnectScope = "openid email " + GoogleOAuthClient.DriveFileScope;
    public const string PickerMimeTypes = "application/json";

    public static string CreateConnectAuthorizeUrl(
        string clientId,
        string redirectUri,
        string challenge,
        string state)
        => CreateAuthorizeUrl(clientId, redirectUri, ConnectScope, challenge, state, picker: false);

    public static string CreatePickerAuthorizeUrl(
        string clientId,
        string redirectUri,
        string challenge,
        string state)
        => CreateAuthorizeUrl(clientId, redirectUri, GoogleOAuthClient.DriveFileScope, challenge, state, picker: true);

    public static string CreateAuthorizeUrl(
        string clientId,
        string redirectUri,
        string scope,
        string challenge,
        string state,
        bool picker)
    {
        var url = "https://accounts.google.com/o/oauth2/v2/auth"
            + "?client_id=" + Uri.EscapeDataString(clientId)
            + "&redirect_uri=" + Uri.EscapeDataString(redirectUri)
            + "&response_type=code"
            + "&scope=" + Uri.EscapeDataString(scope)
            + "&code_challenge=" + Uri.EscapeDataString(challenge)
            + "&code_challenge_method=S256"
            + "&state=" + Uri.EscapeDataString(state)
            + "&access_type=offline"
            + "&prompt=consent";
        if (!picker)
        {
            return url;
        }

        return url
            + "&trigger_onepick=true"
            + "&mimetypes=" + Uri.EscapeDataString(PickerMimeTypes);
    }

    public static bool LooksLikeCallback(string path, string query)
    {
        if (!IsCallbackPath(path))
        {
            return false;
        }

        return QueryHas(query, "code") || QueryHas(query, "error") || QueryHas(query, "state") || QueryHas(query, "picked_file_ids");
    }

    public static bool IsCallbackPath(string path)
        => string.Equals(path, "/", StringComparison.Ordinal)
            || string.Equals(path, "/callback", StringComparison.OrdinalIgnoreCase);

    public static GoogleOAuthCallback ParseCallback(string query)
        => new(
            QueryValue(query, "code"),
            QueryValue(query, "error"),
            QueryValue(query, "state"),
            QueryValue(query, "picked_file_ids"));

    public static GoogleOAuthCallbackResult Evaluate(
        GoogleOAuthCallback callback,
        string expectedState,
        bool requirePickedFile)
    {
        if (string.IsNullOrWhiteSpace(callback.Code)
            && string.IsNullOrWhiteSpace(callback.Error)
            && string.IsNullOrWhiteSpace(callback.State)
            && string.IsNullOrWhiteSpace(callback.PickedFileIds))
        {
            return new GoogleOAuthCallbackResult(GoogleOAuthCallbackKind.Ignore, null, null, string.Empty);
        }

        if (!string.Equals(callback.State, expectedState, StringComparison.Ordinal))
        {
            return new GoogleOAuthCallbackResult(
                GoogleOAuthCallbackKind.StateMismatch,
                null,
                null,
                "Google sign-in was cancelled or failed.");
        }

        if (!string.IsNullOrWhiteSpace(callback.Error) || string.IsNullOrWhiteSpace(callback.Code))
        {
            var cancelled = string.Equals(callback.Error, "access_denied", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(callback.Error);
            return new GoogleOAuthCallbackResult(
                cancelled ? GoogleOAuthCallbackKind.Cancelled : GoogleOAuthCallbackKind.MissingCode,
                null,
                null,
                requirePickedFile
                    ? "No shared budget was selected."
                    : "Google sign-in was cancelled or failed.");
        }

        if (!requirePickedFile)
        {
            return new GoogleOAuthCallbackResult(GoogleOAuthCallbackKind.Success, callback.Code, null, string.Empty);
        }

        var fileId = FirstFileId(callback.PickedFileIds);
        if (string.IsNullOrWhiteSpace(fileId))
        {
            return new GoogleOAuthCallbackResult(
                GoogleOAuthCallbackKind.MissingPickedFile,
                callback.Code,
                null,
                "No shared budget was selected.");
        }

        return new GoogleOAuthCallbackResult(GoogleOAuthCallbackKind.Success, callback.Code, fileId, string.Empty);
    }

    public static string? FirstFileId(string? pickedFileIds)
    {
        if (string.IsNullOrWhiteSpace(pickedFileIds))
        {
            return null;
        }

        var parts = pickedFileIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 0 ? null : parts[0];
    }

    public static string? QueryValue(string query, string name)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        var pairs = query.Split('&', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < pairs.Length; i++)
        {
            var pair = pairs[i];
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            var key = eq < 0 ? pair : pair[..eq];
            if (!string.Equals(Uri.UnescapeDataString(key), name, StringComparison.Ordinal))
            {
                continue;
            }

            return eq < 0 ? string.Empty : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
        }

        return null;
    }

    private static bool QueryHas(string query, string name)
        => QueryValue(query, name) is not null;
}
