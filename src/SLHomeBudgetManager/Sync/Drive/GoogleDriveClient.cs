using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SLHomeBudgetManager.Data;
using SLHomeBudgetManager.Sync.OAuth;

namespace SLHomeBudgetManager.Sync.Drive;

internal sealed class GoogleDriveClient : IDriveTransport, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;
    private readonly Func<CancellationToken, Task<string>> _accessTokenFactory;

    public GoogleDriveClient(Func<CancellationToken, Task<string>> accessTokenFactory)
        : this(CreateHttpClient(), accessTokenFactory, ownsClient: true)
    {
    }

    internal GoogleDriveClient(HttpClient httpClient, Func<CancellationToken, Task<string>> accessTokenFactory, bool ownsClient = false)
    {
        _httpClient = httpClient;
        _accessTokenFactory = accessTokenFactory;
        _ownsClient = ownsClient;
        _httpClient.DefaultRequestHeaders.ExpectContinue = false;
    }

    internal static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            Expect100ContinueTimeout = TimeSpan.Zero,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };
        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(30),
            DefaultRequestVersion = HttpVersion.Version11,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower
        };
        client.DefaultRequestHeaders.ExpectContinue = false;
        return client;
    }

    public async Task<DriveFileMetadata> CreateFolderAsync(string name, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(
            new DriveCreateFileRequest
            {
                Name = name,
                MimeType = "application/vnd.google-apps.folder"
            },
            GoogleDriveJsonContext.Default.DriveCreateFileRequest);
        using var request = await CreateRequestAsync(HttpMethod.Post, "https://www.googleapis.com/drive/v3/files?fields=id,name,mimeType,version", cancellationToken).ConfigureAwait(false);
        request.Content = CreateJsonContent(payload);
        return await SendMetadataAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<DriveFileMetadata> UploadNewFileAsync(string folderId, string name, string json, CancellationToken cancellationToken)
    {
        var metadata = JsonSerializer.Serialize(
            new DriveCreateFileRequest
            {
                Name = name,
                MimeType = "application/json",
                Parents = [folderId]
            },
            GoogleDriveJsonContext.Default.DriveCreateFileRequest);
        var boundary = "slbudget_" + Guid.NewGuid().ToString("N");
        var body = "--" + boundary + "\r\nContent-Type: application/json; charset=UTF-8\r\n\r\n"
            + metadata
            + "\r\n--" + boundary + "\r\nContent-Type: application/json; charset=UTF-8\r\n\r\n"
            + json
            + "\r\n--" + boundary + "--\r\n";
        using var request = await CreateRequestAsync(
            HttpMethod.Post,
            "https://www.googleapis.com/upload/drive/v3/files?uploadType=multipart&fields=id,name,mimeType,version",
            cancellationToken).ConfigureAwait(false);
        request.Content = CreateBytesContent(Encoding.UTF8.GetBytes(body), "multipart/related");
        request.Content.Headers.ContentType!.Parameters.Add(new NameValueHeaderValue("boundary", boundary));
        return await SendUploadAsync(request, "create", cancellationToken).ConfigureAwait(false);
    }

    public async Task<DriveDownload> DownloadAsync(string fileId, CancellationToken cancellationToken)
    {
        var metadata = await GetMetadataAsync(fileId, cancellationToken).ConfigureAwait(false);
        using var request = await CreateRequestAsync(
            HttpMethod.Get,
            "https://www.googleapis.com/drive/v3/files/" + Uri.EscapeDataString(fileId) + "?alt=media",
            cancellationToken).ConfigureAwait(false);
        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("Could not download the shared budget file.");
        }

        return new DriveDownload { Json = json, Metadata = metadata };
    }

    public async Task<DriveFileMetadata> GetMetadataAsync(string fileId, CancellationToken cancellationToken)
    {
        using var request = await CreateRequestAsync(
            HttpMethod.Get,
            "https://www.googleapis.com/drive/v3/files/" + Uri.EscapeDataString(fileId) + "?fields=id,name,mimeType,version,md5Checksum,headRevisionId",
            cancellationToken).ConfigureAwait(false);
        return await SendMetadataAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<DriveFileMetadata> UploadAsync(string fileId, string json, string? etag, CancellationToken cancellationToken)
    {
        using var request = await CreateRequestAsync(
            HttpMethod.Patch,
            "https://www.googleapis.com/upload/drive/v3/files/" + Uri.EscapeDataString(fileId) + "?uploadType=media&fields=id,name,mimeType,version",
            cancellationToken).ConfigureAwait(false);
        request.Content = CreateJsonContent(json);
        if (IsHttpETag(etag))
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        var started = Stopwatch.StartNew();
        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            throw new DrivePreconditionFailedException();
        }

        var metadata = await ReadMetadataAsync(response, cancellationToken).ConfigureAwait(false);
        AppLog.Info("Drive sync: upload finished in " + started.ElapsedMilliseconds + " ms.");
        return metadata;
    }

    public async Task ShareWriterAsync(string fileId, string email, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(
            new DrivePermissionRequest { EmailAddress = email },
            GoogleDriveJsonContext.Default.DrivePermissionRequest);
        using var request = await CreateRequestAsync(
            HttpMethod.Post,
            "https://www.googleapis.com/drive/v3/files/" + Uri.EscapeDataString(fileId) + "/permissions?sendNotificationEmail=true",
            cancellationToken).ConfigureAwait(false);
        request.Content = CreateJsonContent(payload);
        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("Could not share the budget with that email.");
        }
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _httpClient.Dispose();
        }
    }

    internal static bool IsHttpETag(string? etag)
    {
        if (string.IsNullOrWhiteSpace(etag))
        {
            return false;
        }

        var value = etag.Trim();
        return value.StartsWith('"') || value.StartsWith("W/\"", StringComparison.Ordinal);
    }

    private async Task<HttpRequestMessage> CreateRequestAsync(HttpMethod method, string url, CancellationToken cancellationToken)
    {
        var token = await _accessTokenFactory(cancellationToken).ConfigureAwait(false);
        var request = new HttpRequestMessage(method, url)
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrLower
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.ExpectContinue = false;
        return request;
    }

    private async Task<DriveFileMetadata> SendMetadataAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        return await ReadMetadataAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private async Task<DriveFileMetadata> SendUploadAsync(HttpRequestMessage request, string action, CancellationToken cancellationToken)
    {
        var started = Stopwatch.StartNew();
        var metadata = await SendMetadataAsync(request, cancellationToken).ConfigureAwait(false);
        AppLog.Info("Drive sync: " + action + " upload finished in " + started.ElapsedMilliseconds + " ms.");
        return metadata;
    }

    private static ByteArrayContent CreateJsonContent(string json)
        => CreateBytesContent(Encoding.UTF8.GetBytes(json), "application/json");

    private static ByteArrayContent CreateBytesContent(byte[] bytes, string mediaType)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType) { CharSet = "utf-8" };
        content.Headers.ContentLength = bytes.Length;
        return content;
    }

    private static async Task<DriveFileMetadata> ReadMetadataAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("Google Drive request failed.");
        }

        var file = JsonSerializer.Deserialize(json, GoogleDriveJsonContext.Default.DriveFileResponse)
            ?? throw new InvalidOperationException("Google Drive returned an empty file.");
        if (string.IsNullOrWhiteSpace(file.Id))
        {
            throw new InvalidOperationException("Google Drive returned a file without an id.");
        }

        var etag = response.Headers.ETag?.Tag;
        return new DriveFileMetadata
        {
            Id = file.Id,
            Name = file.Name,
            MimeType = file.MimeType,
            Version = file.Version ?? file.HeadRevisionId,
            ETag = string.IsNullOrWhiteSpace(etag) ? file.Md5Checksum : etag
        };
    }
}

internal sealed class DrivePreconditionFailedException : Exception
{
    public DrivePreconditionFailedException()
        : base("The shared budget changed on Google Drive.")
    {
    }
}
