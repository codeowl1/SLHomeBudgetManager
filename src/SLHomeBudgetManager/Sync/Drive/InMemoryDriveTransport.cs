namespace SLHomeBudgetManager.Sync.Drive;

internal sealed class InMemoryDriveTransport : IDriveTransport
{
    private readonly Dictionary<string, MemoryFile> _files = new(StringComparer.Ordinal);
    private int _nextId = 1;
    public bool Online { get; set; } = true;
    public List<string> SharedEmails { get; } = [];
    public int UploadCount { get; private set; }

    public Task<DriveFileMetadata> CreateFolderAsync(string name, CancellationToken cancellationToken)
    {
        EnsureOnline();
        var id = "folder-" + _nextId++;
        _files[id] = new MemoryFile
        {
            Id = id,
            Name = name,
            MimeType = "application/vnd.google-apps.folder",
            Json = string.Empty,
            Version = 1
        };
        return Task.FromResult(ToMetadata(_files[id]));
    }

    public Task<DriveFileMetadata> UploadNewFileAsync(string folderId, string name, string json, CancellationToken cancellationToken)
    {
        EnsureOnline();
        var id = "file-" + _nextId++;
        _files[id] = new MemoryFile
        {
            Id = id,
            Name = name,
            MimeType = "application/json",
            Json = json,
            Version = 1,
            ParentId = folderId
        };
        return Task.FromResult(ToMetadata(_files[id]));
    }

    public Task<DriveDownload> DownloadAsync(string fileId, CancellationToken cancellationToken)
    {
        EnsureOnline();
        var file = Require(fileId);
        return Task.FromResult(new DriveDownload { Json = file.Json, Metadata = ToMetadata(file) });
    }

    public Task<DriveFileMetadata> GetMetadataAsync(string fileId, CancellationToken cancellationToken)
    {
        EnsureOnline();
        return Task.FromResult(ToMetadata(Require(fileId)));
    }

    public Task<DriveFileMetadata> UploadAsync(string fileId, string json, string? etag, CancellationToken cancellationToken)
    {
        EnsureOnline();
        var file = Require(fileId);
        if (!string.IsNullOrWhiteSpace(etag) && !string.Equals(etag, file.ETag, StringComparison.Ordinal))
        {
            throw new DrivePreconditionFailedException();
        }

        file.Json = json;
        file.Version++;
        file.ETag = "etag-" + file.Version;
        UploadCount++;
        return Task.FromResult(ToMetadata(file));
    }

    public Task ShareWriterAsync(string fileId, string email, CancellationToken cancellationToken)
    {
        EnsureOnline();
        _ = Require(fileId);
        SharedEmails.Add(email);
        return Task.CompletedTask;
    }

    public void ReplaceJson(string fileId, string json)
    {
        var file = Require(fileId);
        file.Json = json;
        file.Version++;
        file.ETag = "etag-" + file.Version;
    }

    public string ReadJson(string fileId) => Require(fileId).Json;

    private MemoryFile Require(string fileId)
        => _files.TryGetValue(fileId, out var file)
            ? file
            : throw new InvalidOperationException("The fake Drive file was not found.");

    private void EnsureOnline()
    {
        if (!Online)
        {
            throw new HttpRequestException("The fake Drive transport is offline.");
        }
    }

    private static DriveFileMetadata ToMetadata(MemoryFile file)
        => new()
        {
            Id = file.Id,
            Name = file.Name,
            MimeType = file.MimeType,
            Version = file.Version.ToString(),
            ETag = file.ETag
        };

    private sealed class MemoryFile
    {
        public required string Id { get; init; }

        public required string Name { get; init; }

        public required string MimeType { get; init; }

        public string Json { get; set; } = string.Empty;

        public int Version { get; set; }

        public string ETag { get; set; } = "etag-1";

        public string? ParentId { get; init; }
    }
}
