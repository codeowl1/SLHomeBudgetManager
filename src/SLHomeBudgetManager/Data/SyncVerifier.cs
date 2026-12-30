using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.Sync;
using SLHomeBudgetManager.Sync.Drive;

namespace SLHomeBudgetManager.Data;

internal static class SyncVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-sync-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            failures += VerifyMigrationAddsIdentity(tempDir);
            failures += VerifyConcurrentEditsKept(tempDir);
            failures += VerifyLastWriterWins(tempDir);
            failures += VerifyTombstoneDelete(tempDir);
            failures += VerifyBackupOverwrite(tempDir);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL sync verifier crashed: " + ex);
            failures++;
        }
        finally
        {
            try
            {
                Directory.Delete(tempDir, recursive: true);
            }
            catch (IOException)
            {
            }
        }

        if (failures == 0)
        {
            Console.WriteLine("Sync verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " sync verification check(s) failed.");
        return 1;
    }

    private static int VerifyMigrationAddsIdentity(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "legacy-ids.json");
        File.WriteAllText(path, """
            {
              "version": 4,
              "title": "Budget Summary",
              "isSampleData": false,
              "activeYear": 2026,
              "years": {
                "2026": {
                  "title": "Budget Summary",
                  "isSampleData": false,
                  "categories": [
                    { "id": "income", "subcategoriesEnabled": false, "items": [ { "name": "Wage", "amount": 1000, "period": "Yearly" } ], "subcategories": [] },
                    { "id": "living-expenses", "subcategoriesEnabled": true, "items": [], "subcategories": [ { "id": "house-utilities", "name": "House & Utilities", "fillHex": "#D9EAD3", "accentHex": "#5B8A4A", "items": [ { "name": "Rates", "amount": 200, "period": "Yearly" } ] } ] },
                    { "id": "debt", "subcategoriesEnabled": false, "items": [], "subcategories": [] },
                    { "id": "savings", "subcategoriesEnabled": false, "items": [], "subcategories": [] },
                    { "id": "charity", "subcategoriesEnabled": false, "items": [], "subcategories": [] },
                    { "id": "entertainment", "subcategoriesEnabled": false, "items": [], "subcategories": [] }
                  ]
                }
              },
              "categories": []
            }
            """);

        var store = new BudgetStore(path);
        var archive = store.LoadOrSeed();
        var json = File.ReadAllText(path);
        failures += Expect(archive.ActiveSnapshot.Income.Items.Count == 1, "legacy item without id still loads");
        failures += Expect(!string.IsNullOrWhiteSpace(archive.ActiveSnapshot.Income.Items[0].Id), "legacy item receives a stable id");
        failures += Expect(json.Contains("\"updatedAt\":", StringComparison.Ordinal), "migrated budget.json stores updatedAt");
        failures += Expect(json.Contains("\"version\": 6", StringComparison.Ordinal), "migrated budget.json writes document version 6");
        failures += Expect(json.Contains("\"sampleDataUpdatedAt\":", StringComparison.Ordinal), "migrated budget.json stores sampleDataUpdatedAt");
        failures += Expect(json.Contains("\"id\": \"2026\"", StringComparison.Ordinal), "migrated year stores a stable id");
        return failures;
    }

    private static int VerifyConcurrentEditsKept(string tempDir)
    {
        var failures = 0;
        var setup = CreateConnectedPair(tempDir, "concurrent");
        var localItem = FindItem(setup.LocalArchive, "John Doe Wage");
        var remoteItem = FindItem(setup.RemoteArchive, "Jane Doe Wage");
        failures += Expect(localItem is not null && remoteItem is not null, "sample wages exist for concurrent edit");
        if (localItem is null || remoteItem is null)
        {
            return failures;
        }

        localItem.Update("John Local Wage", 90_000m, BudgetPeriod.Yearly);
        setup.LocalArchive.ActiveSnapshot.Recalculate();
        setup.Coordinator.SaveAndSyncAsync(setup.LocalArchive, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();

        remoteItem.Update("Jane Remote Wage", 40_000m, BudgetPeriod.Yearly);
        setup.RemoteArchive.ActiveSnapshot.Recalculate();
        setup.Transport.ReplaceJson(setup.FileId, BudgetBackup.Serialize(setup.RemoteArchive));

        var merged = setup.Coordinator.SaveAndSyncAsync(setup.LocalArchive, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        failures += Expect(FindItem(merged, "John Local Wage") is not null, "concurrent merge keeps the local item edit");
        failures += Expect(FindItem(merged, "Jane Remote Wage") is not null, "concurrent merge keeps the remote item edit");
        return failures;
    }

    private static int VerifyLastWriterWins(string tempDir)
    {
        var failures = 0;
        var setup = CreateConnectedPair(tempDir, "lww");
        var localItem = FindItem(setup.LocalArchive, "Mortgage");
        failures += Expect(localItem is not null, "mortgage exists for last-writer-wins");
        if (localItem is null)
        {
            return failures;
        }

        localItem.Update("Mortgage Local", 51_000m, BudgetPeriod.Yearly);
        setup.Coordinator.SaveAndSyncAsync(setup.LocalArchive, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        var remote = BudgetStore.ApplyDocument(BudgetStore.ToDocument(setup.LocalArchive));
        var remoteItem = FindItem(remote, "Mortgage Local") ?? FindItem(remote, "Mortgage");
        failures += Expect(remoteItem is not null, "remote copy has the mortgage item");
        if (remoteItem is null)
        {
            return failures;
        }

        remoteItem.Update("Mortgage Remote", 49_000m, BudgetPeriod.Yearly);
        remoteItem.SetUpdatedAt(BudgetTimestamps.UtcNow.AddHours(1));
        setup.Transport.ReplaceJson(setup.FileId, BudgetBackup.Serialize(remote));

        var merged = setup.Coordinator.SaveAndSyncAsync(setup.LocalArchive, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        var winner = FindItem(merged, "Mortgage Remote");
        failures += Expect(winner is not null, "same item keeps the later remote write");
        failures += Expect(FindItem(merged, "Mortgage Local") is null, "same item drops the earlier local write");
        failures += Expect(winner is not null && winner.YearlyAmount == 49_000m, "same item keeps the later amount");
        return failures;
    }

    private static int VerifyTombstoneDelete(string tempDir)
    {
        var failures = 0;
        var setup = CreateConnectedPair(tempDir, "tombstone");
        var item = FindItem(setup.LocalArchive, "Tithe");
        failures += Expect(item is not null, "tithe exists to delete");
        if (item is null)
        {
            return failures;
        }

        setup.LocalArchive.ActiveSnapshot.FindCategory(SampleBudget.CharityId)!.RemoveItem(item.Id);
        var saved = setup.Coordinator.SaveAndSyncAsync(setup.LocalArchive, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        failures += Expect(FindItem(saved, "Tithe") is null, "local delete removes the item before merge");

        var remote = BudgetStore.ApplyDocument(BudgetMerge.Deserialize(setup.Transport.ReadJson(setup.FileId))!);
        failures += Expect(FindItem(remote, "Tithe") is null, "tombstone delete is uploaded to Drive");

        setup.Transport.ReplaceJson(setup.FileId, BudgetBackup.Serialize(setup.RemoteArchive));
        var merged = setup.Coordinator.PollAsync(saved, CancellationToken.None).GetAwaiter().GetResult() ?? saved;
        failures += Expect(FindItem(merged, "Tithe") is null, "tombstone keeps a deleted item from coming back");
        return failures;
    }

    private static int VerifyBackupOverwrite(string tempDir)
    {
        var failures = 0;
        var setup = CreateConnectedPair(tempDir, "overwrite");
        var backup = SampleBudget.CreateArchive();
        backup.ActiveSnapshot.FindCategory(SampleBudget.IncomeId)!.Items[0].Update("Overwrite Wage", 12_345m, BudgetPeriod.Yearly);

        var remote = SampleBudget.CreateArchive();
        remote.ActiveSnapshot.FindCategory(SampleBudget.IncomeId)!.Items[0].Update("Remote Wage", 99_000m, BudgetPeriod.Yearly);
        setup.Transport.ReplaceJson(setup.FileId, BudgetBackup.Serialize(remote));

        var overwritten = setup.Coordinator.SaveAndSyncAsync(backup, overwriteRemote: true, CancellationToken.None).GetAwaiter().GetResult();
        failures += Expect(FindItem(overwritten, "Overwrite Wage") is not null, "load backup overwrite keeps the backup item");
        failures += Expect(FindItem(overwritten, "Remote Wage") is null, "load backup overwrite wins over a newer remote edit");
        var uploaded = BudgetMerge.Deserialize(setup.Transport.ReadJson(setup.FileId));
        failures += Expect(uploaded is not null, "overwrite uploads a budget document");
        if (uploaded is not null)
        {
            var uploadedArchive = BudgetStore.ApplyDocument(uploaded);
            failures += Expect(FindItem(uploadedArchive, "Overwrite Wage") is not null, "Drive file contains the overwritten backup");
            failures += Expect(FindItem(uploadedArchive, "Remote Wage") is null, "Drive file no longer contains the remote-only edit");
        }

        return failures;
    }

    private static ConnectedSetup CreateConnectedPair(string tempDir, string name)
    {
        var localPath = Path.Combine(tempDir, name + "-local.json");
        var cachePath = Path.Combine(tempDir, name + "-cache.json");
        var tokenPath = Path.Combine(tempDir, name + "-token.bin");
        var keyPath = Path.Combine(tempDir, name + "-token.key");
        var settingsPath = Path.Combine(tempDir, name + "-settings.json");
        var localStore = new BudgetStore(localPath);
        var cacheStore = new BudgetStore(cachePath);
        var archive = localStore.LoadOrSeed();
        cacheStore.Save(archive, stampLocalEdits: false);

        var transport = new InMemoryDriveTransport();
        var folder = transport.CreateFolderAsync(DriveSyncCoordinator.FolderName, CancellationToken.None).GetAwaiter().GetResult();
        var file = transport.UploadNewFileAsync(folder.Id, DriveSyncCoordinator.FileName, BudgetBackup.Serialize(archive), CancellationToken.None).GetAwaiter().GetResult();

        var coordinator = new DriveSyncCoordinator(
            localStore,
            cacheStore,
            new DriveTokenStore(tokenPath, new LocalFileKeyTokenProtector(keyPath)),
            settingsPath);
        coordinator.AttachTransport(transport, "refresh-token", "scotty@example.com");
        coordinator.CreateSharedBudgetAsync(archive, CancellationToken.None).GetAwaiter().GetResult();

        var remote = BudgetStore.ApplyDocument(BudgetStore.ToDocument(archive));
        return new ConnectedSetup(coordinator, transport, coordinator.FileId ?? file.Id, archive, remote);
    }

    private static BudgetItem? FindItem(BudgetArchive archive, string name)
    {
        var snapshot = archive.ActiveSnapshot;
        var found = FindItem(snapshot.Income, name);
        if (found is not null)
        {
            return found;
        }

        for (var i = 0; i < snapshot.OutgoingCategories.Count; i++)
        {
            found = FindItem(snapshot.OutgoingCategories[i], name);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static BudgetItem? FindItem(BudgetCategory category, string name)
    {
        var items = category.CollectItems();
        for (var i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Name, name, StringComparison.Ordinal))
            {
                return items[i];
            }
        }

        return null;
    }

    private static int Expect(bool condition, string message)
    {
        if (condition)
        {
            return 0;
        }

        Console.Error.WriteLine("FAIL " + message);
        return 1;
    }

    private sealed record ConnectedSetup(
        DriveSyncCoordinator Coordinator,
        InMemoryDriveTransport Transport,
        string FileId,
        BudgetArchive LocalArchive,
        BudgetArchive RemoteArchive);
}
