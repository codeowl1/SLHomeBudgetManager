using System.Text.Json.Serialization;

namespace SLHomeBudgetManager.Sync.OAuth;

internal sealed class GoogleTokenResponse
{
    [JsonPropertyName("access_token")]
    public string? AccessToken { get; set; }

    [JsonPropertyName("refresh_token")]
    public string? RefreshToken { get; set; }

    [JsonPropertyName("expires_in")]
    public int ExpiresIn { get; set; }

    [JsonPropertyName("id_token")]
    public string? IdToken { get; set; }

    [JsonPropertyName("token_type")]
    public string? TokenType { get; set; }

    [JsonPropertyName("scope")]
    public string? Scope { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }

    [JsonPropertyName("error_description")]
    public string? ErrorDescription { get; set; }
}

internal sealed class GoogleUserInfo
{
    [JsonPropertyName("email")]
    public string? Email { get; set; }
}

internal sealed class DriveAboutResponse
{
    [JsonPropertyName("user")]
    public DriveAboutUser? User { get; set; }
}

internal sealed class DriveAboutUser
{
    [JsonPropertyName("emailAddress")]
    public string? EmailAddress { get; set; }

    [JsonPropertyName("displayName")]
    public string? DisplayName { get; set; }
}

internal sealed class DriveFileResponse
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("mimeType")]
    public string? MimeType { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }

    [JsonPropertyName("md5Checksum")]
    public string? Md5Checksum { get; set; }

    [JsonPropertyName("headRevisionId")]
    public string? HeadRevisionId { get; set; }
}

internal sealed class DrivePermissionRequest
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "user";

    [JsonPropertyName("role")]
    public string Role { get; set; } = "writer";

    [JsonPropertyName("emailAddress")]
    public string EmailAddress { get; set; } = string.Empty;
}

internal sealed class DriveCreateFileRequest
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("mimeType")]
    public string? MimeType { get; set; }

    [JsonPropertyName("parents")]
    public string[]? Parents { get; set; }
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(GoogleTokenResponse))]
[JsonSerializable(typeof(GoogleUserInfo))]
[JsonSerializable(typeof(DriveAboutResponse))]
[JsonSerializable(typeof(DriveAboutUser))]
[JsonSerializable(typeof(DriveFileResponse))]
[JsonSerializable(typeof(DrivePermissionRequest))]
[JsonSerializable(typeof(DriveCreateFileRequest))]
internal partial class GoogleDriveJsonContext : JsonSerializerContext
{
}
