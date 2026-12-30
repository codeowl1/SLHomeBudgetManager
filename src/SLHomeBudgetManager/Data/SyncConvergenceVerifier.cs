using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.Sync;
using SLHomeBudgetManager.Sync.Drive;

namespace SLHomeBudgetManager.Data;

internal static class SyncConvergenceVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-sync-convergence-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            failures += VerifySampleResetDismissAndStartFresh(tempDir);
            failures += VerifyClearItemsReset(tempDir);
            failures += VerifyFactorySubcategoryReset(tempDir);
            failures += VerifyLoadBackup(tempDir);
            failures += VerifyDismissWinsOverStaleSampleFlag(tempDir);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL sync convergence verifier crashed: " + ex);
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
            Console.WriteLine("Sync convergence verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " sync convergence verification check(s) failed.");
        return 1;
    }

    private static int VerifySampleResetDismissAndStartFresh(string tempDir)
    {
        var failures = 0;
        var pair = CreatePair(tempDir, "sample-flow", CreateCustomizedArchive());

        pair.ArchiveA = BudgetReset.Create(pair.ArchiveA, BudgetResetKind.Sample);
        pair.ArchiveA = pair.CoordinatorA.SaveAndSyncAsync(pair.ArchiveA, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        failures += Converge(pair, "sample reset", expectSample: true, expectItems: true);

        pair.ArchiveA.ActiveSnapshot.DismissSampleData();
        pair.ArchiveA = pair.CoordinatorA.SaveAndSyncAsync(pair.ArchiveA, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        failures += Expect(!pair.ArchiveA.ActiveSnapshot.IsSampleData, "dismiss clears the sample-data flag on device A");
        failures += Converge(pair, "dismiss", expectSample: false, expectItems: true);

        pair.ArchiveA = BudgetReset.Create(pair.ArchiveA, BudgetResetKind.Sample);
        pair.ArchiveA = pair.CoordinatorA.SaveAndSyncAsync(pair.ArchiveA, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        failures += Converge(pair, "sample reset before start fresh", expectSample: true, expectItems: true);

        pair.ArchiveA.ActiveSnapshot.ZeroAllAmounts();
        pair.ArchiveA = pair.CoordinatorA.SaveAndSyncAsync(pair.ArchiveA, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        failures += Expect(!pair.ArchiveA.ActiveSnapshot.IsSampleData, "start fresh zero amounts clears the sample-data flag");
        failures += Converge(pair, "start fresh zero amounts", expectSample: false, expectItems: true);
        failures += Expect(pair.ArchiveA.ActiveSnapshot.IncomeYearly == 0m, "start fresh zero amounts keeps income at zero after convergence");

        pair.ArchiveA = BudgetReset.Create(pair.ArchiveA, BudgetResetKind.Sample);
        pair.ArchiveA = pair.CoordinatorA.SaveAndSyncAsync(pair.ArchiveA, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        failures += Converge(pair, "sample reset before clear items start fresh", expectSample: true, expectItems: true);

        pair.ArchiveA.ActiveSnapshot.ClearAllItems();
        pair.ArchiveA = pair.CoordinatorA.SaveAndSyncAsync(pair.ArchiveA, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        failures += Expect(!pair.ArchiveA.ActiveSnapshot.IsSampleData, "start fresh clear items clears the sample-data flag");
        failures += Converge(pair, "start fresh clear items", expectSample: false, expectItems: false);
        return failures;
    }

    private static int VerifyClearItemsReset(string tempDir)
    {
        var pair = CreatePair(tempDir, "clear-items", CreateCustomizedArchive());
        pair.ArchiveA = BudgetReset.Create(pair.ArchiveA, BudgetResetKind.ClearItems);
        pair.ArchiveA = pair.CoordinatorA.SaveAndSyncAsync(pair.ArchiveA, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        var failures = Converge(pair, "clear items reset", expectSample: false, expectItems: false);
        failures += Expect(pair.ArchiveA.YearCount == 2 && pair.ArchiveB.YearCount == 2, "clear items reset keeps both years on both devices");
        return failures;
    }

    private static int VerifyFactorySubcategoryReset(string tempDir)
    {
        var pair = CreatePair(tempDir, "factory-subs", CreateCustomizedArchive());
        pair.ArchiveA = BudgetReset.Create(pair.ArchiveA, BudgetResetKind.ClearItemsAndUserSubcategories);
        pair.ArchiveA = pair.CoordinatorA.SaveAndSyncAsync(pair.ArchiveA, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();
        var failures = Converge(pair, "factory subcategory reset", expectSample: false, expectItems: false);
        failures += Expect(pair.ArchiveB.ActiveSnapshot.FindCategory(SampleBudget.IncomeId)?.Subcategories.Count == 0, "factory subcategory reset removes user-created subcategories on device B");
        return failures;
    }

    private static int VerifyLoadBackup(string tempDir)
    {
        var pair = CreatePair(tempDir, "backup", CreateCustomizedArchive());
        var backup = SampleBudget.CreateArchive();
        backup.ActiveSnapshot.DismissSampleData();
        backup.ActiveSnapshot.FindCategory(SampleBudget.IncomeId)!.Items[0].Update("Backup Wage", 12_345m, BudgetPeriod.Yearly);
        pair.ArchiveA = pair.CoordinatorA.SaveAndSyncAsync(backup, overwriteRemote: true, CancellationToken.None).GetAwaiter().GetResult();
        var failures = Converge(pair, "load backup", expectSample: false, expectItems: true);
        failures += Expect(FindItem(pair.ArchiveB, "Backup Wage") is not null, "load backup overwrite reaches device B");
        return failures;
    }

    private static int VerifyDismissWinsOverStaleSampleFlag(string tempDir)
    {
        var failures = 0;
        var pair = CreatePair(tempDir, "dismiss-lww", SampleBudget.CreateArchive());
        pair.ArchiveA.ActiveSnapshot.DismissSampleData();
        pair.ArchiveA = pair.CoordinatorA.SaveAndSyncAsync(pair.ArchiveA, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();

        pair.ArchiveB.ActiveSnapshot.IsSampleData = true;
        pair.ArchiveB.ActiveSnapshot.Touch();
        var merged = BudgetStore.ApplyDocument(
            BudgetMerge.Merge(BudgetStore.ToDocument(pair.ArchiveB), BudgetStore.ToDocument(pair.ArchiveA)));
        failures += Expect(!merged.ActiveSnapshot.IsSampleData, "dismiss sample-data stamp wins over a later unrelated year edit that leaves the stale sample flag set");
        failures += Converge(pair, "dismiss last-writer-wins", expectSample: false, expectItems: true);
        return failures;
    }

    private static int Converge(DevicePair pair, string name, bool expectSample, bool expectItems)
    {
        var failures = 0;
        for (var cycle = 1; cycle <= 4; cycle++)
        {
            pair.ArchiveA = pair.CoordinatorA.SyncNowAsync(pair.ArchiveA, CancellationToken.None).GetAwaiter().GetResult() ?? pair.ArchiveA;
            pair.ArchiveB = pair.CoordinatorB.SyncNowAsync(pair.ArchiveB, CancellationToken.None).GetAwaiter().GetResult() ?? pair.ArchiveB;
        }

        var remote = BudgetStore.ApplyDocument(BudgetMerge.Deserialize(pair.Transport.ReadJson(pair.FileId))!);
        failures += Expect(pair.ArchiveA.ActiveSnapshot.IsSampleData == expectSample, name + " leaves device A sample-data flag stable");
        failures += Expect(pair.ArchiveB.ActiveSnapshot.IsSampleData == expectSample, name + " leaves device B sample-data flag stable");
        failures += Expect(remote.ActiveSnapshot.IsSampleData == expectSample, name + " leaves the remote sample-data flag stable");
        failures += Expect((BudgetBackup.CountItems(pair.ArchiveA) > 0) == expectItems, name + " leaves device A item presence stable");
        failures += Expect((BudgetBackup.CountItems(pair.ArchiveB) > 0) == expectItems, name + " leaves device B item presence stable");
        failures += Expect(BudgetMerge.SameContent(BudgetStore.ToDocument(pair.ArchiveA), BudgetStore.ToDocument(pair.ArchiveB)), name + " converges device A and device B");
        failures += Expect(BudgetMerge.SameContent(BudgetStore.ToDocument(pair.ArchiveA), BudgetStore.ToDocument(remote)), name + " converges device A with the remote file");

        var uploads = pair.Transport.UploadCount;
        pair.ArchiveA = pair.CoordinatorA.SyncNowAsync(pair.ArchiveA, CancellationToken.None).GetAwaiter().GetResult() ?? pair.ArchiveA;
        pair.ArchiveB = pair.CoordinatorB.SyncNowAsync(pair.ArchiveB, CancellationToken.None).GetAwaiter().GetResult() ?? pair.ArchiveB;
        failures += Expect(pair.Transport.UploadCount == uploads, name + " does not push after convergence");
        failures += Expect(pair.ArchiveA.ActiveSnapshot.IsSampleData == expectSample, name + " keeps the sample-data banner stable after an extra sync");
        failures += Expect(pair.CoordinatorA.Status == DriveSyncStatus.Synced, name + " leaves device A synced");
        failures += Expect(pair.CoordinatorB.Status == DriveSyncStatus.Synced, name + " leaves device B synced");
        return failures;
    }

    private static DevicePair CreatePair(string tempDir, string name, BudgetArchive archive)
    {
        var localA = new BudgetStore(Path.Combine(tempDir, name + "-local-a.json"));
        var cacheA = new BudgetStore(Path.Combine(tempDir, name + "-cache-a.json"));
        localA.Save(archive, stampLocalEdits: false);
        cacheA.Save(archive, stampLocalEdits: false);

        var transport = new InMemoryDriveTransport();
        var coordinatorA = new DriveSyncCoordinator(
            localA,
            cacheA,
            new DriveTokenStore(Path.Combine(tempDir, name + "-token-a.bin"), new LocalFileKeyTokenProtector(Path.Combine(tempDir, name + "-token-a.key"))),
            Path.Combine(tempDir, name + "-settings-a.json"));
        coordinatorA.AttachTransport(transport, "refresh-token", "scotty@example.com");
        coordinatorA.CreateSharedBudgetAsync(archive, CancellationToken.None).GetAwaiter().GetResult();

        var settingsB = Path.Combine(tempDir, name + "-settings-b.json");
        File.Copy(Path.Combine(tempDir, name + "-settings-a.json"), settingsB);
        var tokenB = new DriveTokenStore(
            Path.Combine(tempDir, name + "-token-b.bin"),
            new LocalFileKeyTokenProtector(Path.Combine(tempDir, name + "-token-b.key")));
        tokenB.Save("refresh-token");
        var cacheB = new BudgetStore(Path.Combine(tempDir, name + "-cache-b.json"));
        cacheB.Save(archive, stampLocalEdits: false);
        var coordinatorB = new DriveSyncCoordinator(
            new BudgetStore(Path.Combine(tempDir, name + "-local-b.json")),
            cacheB,
            tokenB,
            settingsB);
        coordinatorB.UseTransportFactory(() => transport);
        coordinatorB.RestoreSession();

        return new DevicePair(
            coordinatorA,
            coordinatorB,
            transport,
            coordinatorA.FileId!,
            BudgetStore.ApplyDocument(BudgetStore.ToDocument(archive)),
            BudgetStore.ApplyDocument(BudgetStore.ToDocument(archive)));
    }

    private static BudgetArchive CreateCustomizedArchive()
    {
        var year2026 = SampleBudget.Create();
        year2026.IsSampleData = false;
        year2026.TouchSampleData();
        var income = year2026.FindCategory(SampleBudget.IncomeId)!;
        income.AddItem(new BudgetItem("Custom Wage", 12_000m), null);

        var year2027 = year2026.Clone();
        year2027.FindCategory(SampleBudget.IncomeId)!.AddItem(new BudgetItem("Future Wage", 1_000m), null);
        return new BudgetArchive(2026, new Dictionary<int, BudgetSnapshot>
        {
            [2026] = year2026,
            [2027] = year2027
        });
    }

    private static BudgetItem? FindItem(BudgetArchive archive, string name)
    {
        var items = archive.ActiveSnapshot.Income.CollectItems();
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
            Console.WriteLine("PASS " + message);
            return 0;
        }

        Console.Error.WriteLine("FAIL " + message);
        return 1;
    }

    private sealed class DevicePair
    {
        public DevicePair(
            DriveSyncCoordinator coordinatorA,
            DriveSyncCoordinator coordinatorB,
            InMemoryDriveTransport transport,
            string fileId,
            BudgetArchive archiveA,
            BudgetArchive archiveB)
        {
            CoordinatorA = coordinatorA;
            CoordinatorB = coordinatorB;
            Transport = transport;
            FileId = fileId;
            ArchiveA = archiveA;
            ArchiveB = archiveB;
        }

        public DriveSyncCoordinator CoordinatorA { get; }
        public DriveSyncCoordinator CoordinatorB { get; }
        public InMemoryDriveTransport Transport { get; }
        public string FileId { get; }
        public BudgetArchive ArchiveA { get; set; }
        public BudgetArchive ArchiveB { get; set; }
    }
}
