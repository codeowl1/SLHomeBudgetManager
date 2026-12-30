using SLHomeBudgetManager.Data;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.Sync.Drive;
using SLHomeBudgetManager.Sync.OAuth;

namespace SLHomeBudgetManager.Sync;

internal enum DriveSyncStatus
{
    Disconnected,
    Synced,
    Syncing,
    Offline,
    Error,
    NeedsReconnect
}

internal sealed class DriveSyncCoordinator
{
    public const string FolderName = "SL Home Budget";
    public const string FileName = "budget.json";

    private readonly BudgetStore _localStore;
    private readonly BudgetStore _cacheStore;
    private readonly DriveTokenStore _tokenStore;
    private readonly string _settingsPath;
    private readonly DriveSyncSettings _settings;
    private IDriveTransport? _transport;
    private string? _refreshToken;
    private string? _accessToken;
    private GoogleOAuthClient? _oauth;
    private GoogleDriveClient? _driveClient;
    private Func<IDriveTransport>? _transportFactory;
    private string? _lastUploadedJson;

    public DriveSyncCoordinator(
        BudgetStore localStore,
        BudgetStore cacheStore,
        DriveTokenStore tokenStore,
        string settingsPath)
    {
        _localStore = localStore;
        _cacheStore = cacheStore;
        _tokenStore = tokenStore;
        _settingsPath = settingsPath;
        _settings = DriveSyncSettings.Load(settingsPath);
        _refreshToken = tokenStore.TryLoad();
        Status = DriveSyncStatus.Disconnected;
    }

    public static DriveSyncCoordinator CreateDefault(BudgetStore localStore)
    {
        var cachePath = Path.Combine(TokenProtector.DefaultDirectory, "drive-cache.json");
        var coordinator = new DriveSyncCoordinator(
            localStore,
            new BudgetStore(cachePath),
            DriveTokenStore.CreateDefault(),
            DriveSyncSettings.DefaultPath);
        coordinator.RestoreSession();
        return coordinator;
    }

    public DriveSyncStatus Status { get; private set; }

    public string? LastError { get; private set; }

    public bool IsConnected => _settings.Connected && !string.IsNullOrWhiteSpace(_settings.FileId) && !string.IsNullOrWhiteSpace(_refreshToken);

    public bool NeedsReconnect
        => _settings.Connected
            && !string.IsNullOrWhiteSpace(_settings.FileId)
            && (string.IsNullOrWhiteSpace(_refreshToken) || Status == DriveSyncStatus.NeedsReconnect);

    public bool HasGoogleSession => !string.IsNullOrWhiteSpace(_refreshToken);

    internal bool HasTransport => _transport is not null;

    internal void UseTransportFactory(Func<IDriveTransport> factory) => _transportFactory = factory;

    public string? AccountEmail => _settings.AccountEmail;

    public string? FileId => _settings.FileId;

    public string? FolderId => _settings.FolderId;

    public DateTimeOffset? LastSyncedAt
        => string.IsNullOrWhiteSpace(_settings.LastSyncedAt)
            ? null
            : BudgetTimestamps.Parse(_settings.LastSyncedAt);

    public BudgetStore ActiveStore => IsConnected ? _cacheStore : _localStore;

    public BudgetArchive LoadActiveArchive()
        => ActiveStore.LoadOrSeed();

    public void SaveCache(BudgetArchive archive, bool stampLocalEdits = true)
    {
        if (IsConnected)
        {
            _cacheStore.Save(archive, stampLocalEdits);
            return;
        }

        _localStore.Save(archive, stampLocalEdits);
    }

    public void AttachTransport(IDriveTransport transport, string refreshToken, string? email)
    {
        _transport = transport;
        _refreshToken = refreshToken;
        _settings.AccountEmail = email;
        _tokenStore.Save(refreshToken);
    }

    public void RestoreSession()
    {
        if (!_settings.Connected || string.IsNullOrWhiteSpace(_settings.FileId))
        {
            Status = DriveSyncStatus.Disconnected;
            LastError = null;
            return;
        }

        if (string.IsNullOrWhiteSpace(_refreshToken))
        {
            ClearTransport();
            Status = DriveSyncStatus.NeedsReconnect;
            LastError = "Reconnect Google Drive.";
            return;
        }

        EnsureTransport();
        Status = DriveSyncStatus.Synced;
        LastError = null;
    }

    public async Task ConnectGoogleAsync(CancellationToken cancellationToken)
    {
        _oauth ??= new GoogleOAuthClient();
        var session = await _oauth.ConnectAsync(cancellationToken).ConfigureAwait(false);
        _refreshToken = session.RefreshToken;
        _accessToken = session.AccessToken;
        _tokenStore.Save(session.RefreshToken);
        _settings.AccountEmail = session.Email;
        _settings.Save(_settingsPath);
        _driveClient?.Dispose();
        _driveClient = new GoogleDriveClient(GetAccessTokenAsync);
        _transport = _driveClient;
    }

    public async Task CreateSharedBudgetAsync(BudgetArchive archive, CancellationToken cancellationToken)
    {
        var transport = RequireTransport();
        Status = DriveSyncStatus.Syncing;
        var folder = await transport.CreateFolderAsync(FolderName, cancellationToken).ConfigureAwait(false);
        var json = BudgetBackup.Serialize(archive);
        var file = await transport.UploadNewFileAsync(folder.Id, FileName, json, cancellationToken).ConfigureAwait(false);
        _cacheStore.Save(archive, stampLocalEdits: false);
        _settings.Connected = true;
        _settings.FolderId = folder.Id;
        _settings.FileId = file.Id;
        _settings.ETag = file.ETag;
        _settings.Version = file.Version;
        RememberSynced();
        _settings.Save(_settingsPath);
        Status = DriveSyncStatus.Synced;
        LastError = null;
    }

    public async Task OpenSharedBudgetAsync(CancellationToken cancellationToken)
    {
        var token = await GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        var fileId = await GooglePickerHost.PickSharedFileAsync(token, cancellationToken).ConfigureAwait(false);
        await OpenSharedBudgetByIdAsync(fileId, cancellationToken).ConfigureAwait(false);
    }

    public async Task OpenSharedBudgetByIdAsync(string fileId, CancellationToken cancellationToken)
    {
        var transport = RequireTransport();
        Status = DriveSyncStatus.Syncing;
        var download = await transport.DownloadAsync(fileId, cancellationToken).ConfigureAwait(false);
        if (!BudgetBackup.TryParse(download.Json, out var archive, out var error) || archive is null)
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? "The shared file is not a valid budget." : error);
        }

        _cacheStore.Save(archive, stampLocalEdits: false);
        _settings.Connected = true;
        _settings.FileId = fileId;
        _settings.ETag = download.Metadata.ETag;
        _settings.Version = download.Metadata.Version;
        RememberSynced();
        _settings.Save(_settingsPath);
        Status = DriveSyncStatus.Synced;
        LastError = null;
    }

    public async Task ShareAsync(string email, CancellationToken cancellationToken)
    {
        var transport = RequireTransport();
        var target = !string.IsNullOrWhiteSpace(_settings.FolderId) ? _settings.FolderId : _settings.FileId;
        if (string.IsNullOrWhiteSpace(target))
        {
            throw new InvalidOperationException("Connect a shared budget before sharing.");
        }

        await transport.ShareWriterAsync(target, email, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(_settings.FileId) && !string.Equals(target, _settings.FileId, StringComparison.Ordinal))
        {
            await transport.ShareWriterAsync(_settings.FileId, email, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<BudgetArchive> SaveAndSyncAsync(BudgetArchive archive, bool overwriteRemote, CancellationToken cancellationToken)
    {
        if (!IsConnected)
        {
            _localStore.Save(archive);
            Status = NeedsReconnect ? DriveSyncStatus.NeedsReconnect : DriveSyncStatus.Disconnected;
            return archive;
        }

        if (overwriteRemote)
        {
            var stamped = BudgetMerge.StampOverwrite(BudgetStore.ToDocument(archive), BudgetTimestamps.UtcNow);
            archive = BudgetStore.ApplyDocument(stamped);
        }

        _cacheStore.Save(archive, stampLocalEdits: !overwriteRemote);
        return await PushAsync(archive, overwriteRemote, cancellationToken).ConfigureAwait(false);
    }

    public Task<BudgetArchive?> PollAsync(BudgetArchive current, CancellationToken cancellationToken)
        => SyncNowAsync(current, cancellationToken);

    public async Task<BudgetArchive?> SyncNowAsync(BudgetArchive current, CancellationToken cancellationToken)
    {
        if (!IsConnected)
        {
            if (NeedsReconnect)
            {
                Status = DriveSyncStatus.NeedsReconnect;
                LastError = "Reconnect Google Drive.";
            }

            return null;
        }

        try
        {
            Status = DriveSyncStatus.Syncing;
            var merged = await MergeRemoteAsync(current, cancellationToken).ConfigureAwait(false);
            var pushed = await PushAsync(merged, overwriteRemote: false, cancellationToken).ConfigureAwait(false);
            if (Status == DriveSyncStatus.Syncing)
            {
                Status = DriveSyncStatus.Synced;
                LastError = null;
            }

            return ArchivesMatch(current, pushed) ? null : pushed;
        }
        catch (HttpRequestException ex)
        {
            Status = DriveSyncStatus.Offline;
            LastError = "Offline";
            AppLog.Error("Drive sync: sync failed because the network request failed.", ex);
            return null;
        }
        catch (Exception ex)
        {
            if (IsReconnectFailure(ex))
            {
                MarkNeedsReconnect(ex);
                return null;
            }

            Status = DriveSyncStatus.Error;
            LastError = ex.Message;
            AppLog.Error("Drive sync: sync failed.", ex);
            return null;
        }
    }

    public void Disconnect(BudgetArchive archive)
    {
        _localStore.Save(archive, stampLocalEdits: false);
        _settings.Connected = false;
        _settings.FileId = null;
        _settings.FolderId = null;
        _settings.ETag = null;
        _settings.Version = null;
        _settings.AccountEmail = null;
        _settings.LastSyncedAt = null;
        _settings.Save(_settingsPath);
        _tokenStore.Clear();
        _refreshToken = null;
        _accessToken = null;
        ClearTransport();
        Status = DriveSyncStatus.Disconnected;
        LastError = null;
    }

    private async Task<BudgetArchive> PushAsync(BudgetArchive archive, bool overwriteRemote, CancellationToken cancellationToken)
    {
        if (!IsConnected)
        {
            return archive;
        }

        try
        {
            var transport = RequireTransport();
            if (!overwriteRemote)
            {
                var metadata = await transport.GetMetadataAsync(_settings.FileId!, cancellationToken).ConfigureAwait(false);
                if (!string.Equals(metadata.Version, _settings.Version, StringComparison.Ordinal)
                    || (!string.IsNullOrWhiteSpace(_settings.ETag) && !string.Equals(metadata.ETag, _settings.ETag, StringComparison.Ordinal)))
                {
                    archive = await MergeRemoteAsync(archive, cancellationToken).ConfigureAwait(false);
                }
            }

            if (!overwriteRemote)
            {
                var remote = await DownloadDocumentAsync(cancellationToken).ConfigureAwait(false);
                if (remote.Document is not null && BudgetMerge.SameContent(BudgetStore.ToDocument(archive), remote.Document))
                {
                    RememberRemoteMetadata(remote.Metadata);
                    RememberSynced();
                    Status = DriveSyncStatus.Synced;
                    LastError = null;
                    _cacheStore.Save(archive, stampLocalEdits: false);
                    return archive;
                }
            }

            var json = BudgetBackup.Serialize(archive);
            try
            {
                var uploaded = await transport.UploadAsync(_settings.FileId!, json, overwriteRemote ? null : _settings.ETag, cancellationToken).ConfigureAwait(false);
                RememberUpload(archive, uploaded, json);
            }
            catch (DrivePreconditionFailedException)
            {
                archive = await MergeRemoteAsync(archive, cancellationToken).ConfigureAwait(false);
                var remote = BudgetMerge.Deserialize((await transport.DownloadAsync(_settings.FileId!, cancellationToken).ConfigureAwait(false)).Json);
                json = BudgetBackup.Serialize(archive);
                if (remote is not null && BudgetMerge.SameContent(BudgetStore.ToDocument(archive), remote))
                {
                    RememberSynced();
                    Status = DriveSyncStatus.Synced;
                    LastError = null;
                    return archive;
                }

                var uploaded = await transport.UploadAsync(_settings.FileId!, json, _settings.ETag, cancellationToken).ConfigureAwait(false);
                RememberUpload(archive, uploaded, json);
            }
        }
        catch (HttpRequestException ex)
        {
            Status = DriveSyncStatus.Offline;
            LastError = "Offline";
            AppLog.Error("Drive sync: upload failed because the network request failed.", ex);
        }
        catch (Exception ex)
        {
            if (IsReconnectFailure(ex))
            {
                MarkNeedsReconnect(ex);
                return archive;
            }

            Status = DriveSyncStatus.Error;
            LastError = ex.Message;
            AppLog.Error("Drive sync: upload failed.", ex);
        }

        return archive;
    }

    private async Task<BudgetArchive> MergeRemoteAsync(BudgetArchive local, CancellationToken cancellationToken)
    {
        var transport = RequireTransport();
        var download = await transport.DownloadAsync(_settings.FileId!, cancellationToken).ConfigureAwait(false);
        var localDocument = BudgetStore.ToDocument(local);
        var remoteDocument = BudgetMerge.Deserialize(download.Json) ?? localDocument;
        var mergedDocument = BudgetMerge.Merge(localDocument, remoteDocument);
        var merged = BudgetStore.ApplyDocument(mergedDocument);
        _cacheStore.Save(merged, stampLocalEdits: false);
        RememberRemoteMetadata(download.Metadata);
        _lastUploadedJson = download.Json;
        _settings.Save(_settingsPath);
        return merged;
    }

    private async Task<(BudgetDocument? Document, DriveFileMetadata Metadata)> DownloadDocumentAsync(CancellationToken cancellationToken)
    {
        var transport = RequireTransport();
        var download = await transport.DownloadAsync(_settings.FileId!, cancellationToken).ConfigureAwait(false);
        RememberRemoteMetadata(download.Metadata);
        return (BudgetMerge.Deserialize(download.Json), download.Metadata);
    }

    private void RememberUpload(BudgetArchive archive, DriveFileMetadata metadata, string json)
    {
        _cacheStore.Save(archive, stampLocalEdits: false);
        RememberRemoteMetadata(metadata);
        _lastUploadedJson = json;
        RememberSynced();
        _settings.Save(_settingsPath);
        Status = DriveSyncStatus.Synced;
        LastError = null;
    }

    private void RememberRemoteMetadata(DriveFileMetadata metadata)
    {
        _settings.ETag = metadata.ETag;
        _settings.Version = metadata.Version;
    }

    private void RememberSynced()
        => _settings.LastSyncedAt = BudgetTimestamps.Format(BudgetTimestamps.UtcNow);

    private static bool ArchivesMatch(BudgetArchive left, BudgetArchive right)
        => BudgetMerge.SameContent(BudgetStore.ToDocument(left), BudgetStore.ToDocument(right));

    private IDriveTransport RequireTransport()
    {
        EnsureTransport();
        return _transport ?? throw new InvalidOperationException("Google Drive is not connected.");
    }

    private void EnsureTransport()
    {
        if (_transport is not null || !IsConnected)
        {
            return;
        }

        if (_transportFactory is not null)
        {
            _transport = _transportFactory();
            return;
        }

        _driveClient?.Dispose();
        _driveClient = new GoogleDriveClient(GetAccessTokenAsync);
        _transport = _driveClient;
    }

    private void ClearTransport()
    {
        _driveClient?.Dispose();
        _driveClient = null;
        _transport = null;
    }

    private void MarkNeedsReconnect(Exception exception)
    {
        ClearTransport();
        Status = DriveSyncStatus.NeedsReconnect;
        LastError = "Reconnect Google Drive.";
        AppLog.Error("Drive sync: the saved Google Drive session needs to be reconnected.", exception);
    }

    private static bool IsReconnectFailure(Exception exception)
    {
        var message = exception.Message ?? string.Empty;
        return message.Contains("refresh", StringComparison.OrdinalIgnoreCase)
            || message.Contains("invalid_grant", StringComparison.OrdinalIgnoreCase)
            || message.Contains("Reconnect Google Drive", StringComparison.OrdinalIgnoreCase)
            || message.Contains("not connected", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_accessToken))
        {
            return _accessToken;
        }

        if (string.IsNullOrWhiteSpace(_refreshToken))
        {
            throw new InvalidOperationException("Reconnect Google Drive.");
        }

        _oauth ??= new GoogleOAuthClient();
        try
        {
            _accessToken = await _oauth.RefreshAccessTokenAsync(_refreshToken, cancellationToken).ConfigureAwait(false);
            return _accessToken;
        }
        catch (Exception ex)
        {
            MarkNeedsReconnect(ex);
            throw;
        }
    }
}
