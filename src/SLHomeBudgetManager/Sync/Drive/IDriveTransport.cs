namespace SLHomeBudgetManager.Sync.Drive;

internal sealed class DriveFileMetadata
{
    public required string Id { get; init; }

    public string? Name { get; init; }

    public string? ETag { get; init; }

    public string? Version { get; init; }

    public string? MimeType { get; init; }
}

internal sealed class DriveDownload
{
    public required string Json { get; init; }

    public required DriveFileMetadata Metadata { get; init; }
}

internal interface IDriveTransport
{
    Task<DriveFileMetadata> CreateFolderAsync(string name, CancellationToken cancellationToken);

    Task<DriveFileMetadata> UploadNewFileAsync(string folderId, string name, string json, CancellationToken cancellationToken);

    Task<DriveDownload> DownloadAsync(string fileId, CancellationToken cancellationToken);

    Task<DriveFileMetadata> GetMetadataAsync(string fileId, CancellationToken cancellationToken);

    Task<DriveFileMetadata> UploadAsync(string fileId, string json, string? etag, CancellationToken cancellationToken);

    Task ShareWriterAsync(string fileId, string email, CancellationToken cancellationToken);
}
