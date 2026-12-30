using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.Sync;
using SLHomeBudgetManager.Sync.Drive;
using SLHomeBudgetManager.ViewModels;

namespace SLHomeBudgetManager.Data;

internal static class ResetVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-reset-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            failures += VerifySampleReset();
            failures += VerifyClearItems();
            failures += VerifyClearItemsAndUserSubcategories();
            failures += VerifySyncTombstones(tempDir);
            failures += VerifyUnsavedGuard();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL reset verifier crashed: " + ex);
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
            Console.WriteLine("Reset verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " reset verification check(s) failed.");
        return 1;
    }

    private static int VerifySampleReset()
    {
        var failures = 0;
        var previous = CreateCustomizedArchive();
        var reset = BudgetReset.Create(previous, BudgetResetKind.Sample);
        var sample = SampleBudget.Create();

        failures += Expect(reset.YearCount == 1, "sample reset keeps a single first-run year");
        failures += Expect(reset.ActiveYear == BudgetArchive.CurrentCalendarYear, "sample reset uses the current calendar year");
        failures += Expect(reset.ActiveSnapshot.IsSampleData, "sample reset marks the budget as sample data");
        failures += Expect(BudgetBackup.CountItems(reset) == BudgetBackup.CountItems(sample), "sample reset restores the first-run item count");
        failures += Expect(HasFactoryLivingSubcategories(reset.ActiveSnapshot), "sample reset restores default Living Expenses subcategories");
        failures += Expect(reset.ActiveSnapshot.FindCategory(SampleBudget.IncomeId)?.Subcategories.Count == 0, "sample reset removes user-created income subcategories");
        failures += Expect(reset.ActiveSnapshot.FindCategory(SampleBudget.LivingExpensesId)?.SubcategoriesEnabled == true, "sample reset restores the default Living Expenses toggle");
        failures += Expect(reset.ActiveSnapshot.FindCategory(SampleBudget.IncomeId)?.SubcategoriesEnabled == false, "sample reset restores the default Income toggle");
        failures += Expect(FindItem(reset, "Custom Wage") is null, "sample reset removes customized items");
        failures += Expect(FindItem(reset, "John Doe Wage") is not null, "sample reset restores the sample income item");
        failures += Expect(HasTombstone(reset, BudgetTombstone.YearKind, "2027"), "sample reset tombstones extra years");
        failures += Expect(HasItemTombstone(reset, previous, "Custom Wage"), "sample reset tombstones customized items");
        return failures;
    }

    private static int VerifyClearItems()
    {
        var failures = 0;
        var previous = CreateCustomizedArchive();
        var reset = BudgetReset.Create(previous, BudgetResetKind.ClearItems);
        var living = reset.ActiveSnapshot.FindCategory(SampleBudget.LivingExpensesId);
        var income = reset.ActiveSnapshot.FindCategory(SampleBudget.IncomeId);
        var renamed = living?.FindSubcategory("house-utilities");
        var customId = FindSubcategoryId(previous.ActiveSnapshot.FindCategory(SampleBudget.IncomeId), "Side income");
        var custom = customId is null ? null : income?.FindSubcategory(customId);

        failures += Expect(reset.YearCount == 2, "clear items keeps every year");
        failures += Expect(reset.ContainsYear(2026) && reset.ContainsYear(2027), "clear items keeps 2026 and 2027");
        failures += Expect(BudgetBackup.CountItems(reset) == 0, "clear items deletes every item in every year");
        failures += Expect(!reset.ActiveSnapshot.IsSampleData, "clear items marks the budget as not sample data");
        failures += Expect(reset.GetYear(2027)?.IsSampleData == false, "clear items marks extra years as not sample data");
        failures += Expect(renamed is not null && renamed.Name == "Household", "clear items keeps renamed default subcategories");
        failures += Expect(renamed is not null && renamed.FillHex == "#ABCDEF", "clear items keeps recoloured default subcategories");
        failures += Expect(custom is not null, "clear items keeps user-created subcategories");
        failures += Expect(income?.SubcategoriesEnabled == true, "clear items keeps the current Income Subcategories toggle");
        failures += Expect(living?.SubcategoriesEnabled == false, "clear items keeps the current Living Expenses Subcategories toggle");
        failures += Expect(HasItemTombstone(reset, previous, "Custom Wage"), "clear items tombstones deleted items");
        failures += Expect(!HasTombstone(reset, BudgetTombstone.YearKind, "2027"), "clear items does not tombstone kept years");
        return failures;
    }

    private static int VerifyClearItemsAndUserSubcategories()
    {
        var failures = 0;
        var previous = CreateCustomizedArchive();
        var reset = BudgetReset.Create(previous, BudgetResetKind.ClearItemsAndUserSubcategories);
        var living = reset.GetYear(2026)?.FindCategory(SampleBudget.LivingExpensesId);
        var income = reset.GetYear(2026)?.FindCategory(SampleBudget.IncomeId);
        var house = living?.FindSubcategory("house-utilities");

        failures += Expect(reset.YearCount == 2, "factory subcategory reset keeps every year");
        failures += Expect(BudgetBackup.CountItems(reset) == 0, "factory subcategory reset deletes every item");
        failures += Expect(reset.GetYear(2026)?.IsSampleData == false, "factory subcategory reset marks 2026 as not sample data");
        failures += Expect(reset.GetYear(2027)?.IsSampleData == false, "factory subcategory reset marks 2027 as not sample data");
        failures += Expect(HasFactoryLivingSubcategories(reset.GetYear(2026)!), "factory subcategory reset restores default Living Expenses names and colours");
        failures += Expect(HasFactoryLivingSubcategories(reset.GetYear(2027)!), "factory subcategory reset restores default subcategories in every year");
        failures += Expect(house is not null && house.Name == "House & Utilities", "factory subcategory reset undoes default subcategory renames");
        failures += Expect(income?.Subcategories.Count == 0, "factory subcategory reset removes user-created income subcategories");
        failures += Expect(living?.SubcategoriesEnabled == true, "factory subcategory reset restores the default Living Expenses toggle");
        failures += Expect(income?.SubcategoriesEnabled == false, "factory subcategory reset restores the default Income toggle");
        var customId = FindSubcategoryId(previous.ActiveSnapshot.FindCategory(SampleBudget.IncomeId), "Side income");
        failures += Expect(customId is not null && HasTombstone(reset, BudgetTombstone.SubcategoryKind, customId), "factory subcategory reset tombstones user-created subcategories");
        return failures;
    }

    private static int VerifySyncTombstones(string tempDir)
    {
        var failures = 0;
        failures += VerifySyncReset(tempDir, "sample", BudgetResetKind.Sample, expectSample: true, expectYears: 1, expectItems: true);
        failures += VerifySyncReset(tempDir, "clear-items", BudgetResetKind.ClearItems, expectSample: false, expectYears: 2, expectItems: false);
        failures += VerifySyncReset(tempDir, "factory-subs", BudgetResetKind.ClearItemsAndUserSubcategories, expectSample: false, expectYears: 2, expectItems: false);
        return failures;
    }

    private static int VerifySyncReset(
        string tempDir,
        string name,
        BudgetResetKind kind,
        bool expectSample,
        int expectYears,
        bool expectItems)
    {
        var failures = 0;
        var setup = CreateConnectedCustomizedPair(tempDir, name);
        var reset = BudgetReset.Create(setup.LocalArchive, kind);
        var saved = setup.Coordinator.SaveAndSyncAsync(reset, overwriteRemote: false, CancellationToken.None).GetAwaiter().GetResult();

        failures += Expect(saved.YearCount == expectYears, name + " sync keeps the expected year count");
        failures += Expect(saved.ActiveSnapshot.IsSampleData == expectSample, name + " sync keeps the expected sample-data flag");
        failures += Expect((BudgetBackup.CountItems(saved) > 0) == expectItems, name + " sync keeps the expected item presence");

        setup.Transport.ReplaceJson(setup.FileId, BudgetBackup.Serialize(setup.RemoteArchive));
        var merged = setup.Coordinator.PollAsync(saved, CancellationToken.None).GetAwaiter().GetResult() ?? saved;
        failures += Expect(FindItem(merged, "Custom Wage") is null, name + " tombstones stop a deleted item from coming back");
        failures += Expect(FindItem(merged, "John Doe Wage") is null || kind == BudgetResetKind.Sample, name + " does not resurrect pre-reset sample wages unless sample data was restored");
        if (kind != BudgetResetKind.Sample)
        {
            failures += Expect(merged.YearCount == 2, name + " keeps both years after a stale remote poll");
            failures += Expect(BudgetBackup.CountItems(merged) == 0, name + " keeps items cleared after a stale remote poll");
        }
        else
        {
            failures += Expect(merged.YearCount == 1, "sample reset keeps a single year after a stale remote poll");
            failures += Expect(FindItem(merged, "John Doe Wage") is not null, "sample reset keeps restored sample items after a stale remote poll");
        }

        if (kind == BudgetResetKind.ClearItemsAndUserSubcategories)
        {
            failures += Expect(merged.ActiveSnapshot.FindCategory(SampleBudget.IncomeId)?.Subcategories.Count == 0, "factory subcategory reset does not resurrect user-created subcategories");
        }

        if (kind == BudgetResetKind.ClearItems)
        {
            failures += Expect(FindSubcategoryId(merged.ActiveSnapshot.FindCategory(SampleBudget.IncomeId), "Side income") is not null, "clear items keeps user-created subcategories after a stale remote poll");
        }

        return failures;
    }

    private static int VerifyUnsavedGuard()
    {
        var failures = 0;
        failures += VerifyResetGuard(BudgetResetKind.Sample, vm => vm.OpenResetSampleCommand);
        failures += VerifyResetGuard(BudgetResetKind.ClearItems, vm => vm.OpenClearItemsCommand);
        failures += VerifyResetGuard(BudgetResetKind.ClearItemsAndUserSubcategories, vm => vm.OpenClearItemsAndSubcategoriesCommand);
        return failures;
    }

    private static int VerifyResetGuard(BudgetResetKind kind, Func<MainWindowViewModel, System.Windows.Input.ICommand> command)
    {
        var failures = 0;
        var vm = new MainWindowViewModel(SampleBudget.Create(), store: null, checkForUpdatesOnStartup: false);
        vm.ShowPage(SampleBudget.LivingExpensesId);
        var page = vm.CategoryPage ?? throw new InvalidOperationException("Category page missing.");
        page.BeginAdd();
        page.Editor.Name = "Reset guard item";
        command(vm).Execute(null);
        failures += Expect(vm.IsUnsavedChangesVisible, kind + " prompts before reset while the editor is dirty");
        failures += Expect(!vm.IsResetConfirmVisible, kind + " does not open the reset confirm while unsaved changes are pending");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(!vm.IsResetConfirmVisible, kind + " keep editing cancels reset");

        command(vm).Execute(null);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(vm.IsResetConfirmVisible, kind + " discard continues to the reset confirm");
        vm.CancelResetCommand.Execute(null);
        return failures;
    }

    private static BudgetArchive CreateCustomizedArchive()
    {
        var year2026 = SampleBudget.Create();
        year2026.IsSampleData = false;
        var income = year2026.FindCategory(SampleBudget.IncomeId)!;
        income.SetSubcategoriesEnabled(true);
        var side = income.AddSubcategory("Side income", "#D9EAD3", "#5B8A4A");
        income.AddItem(new BudgetItem("Custom Wage", 12_000m), side.Id);

        var living = year2026.FindCategory(SampleBudget.LivingExpensesId)!;
        living.SetSubcategoriesEnabled(false);
        living.UpdateSubcategory("house-utilities", "Household", "#ABCDEF", "#123456");
        living.AddSubcategory("Pets extra", "#E6B8AF", "#B56A5C");

        var year2027 = year2026.Clone();
        year2027.IsSampleData = false;
        year2027.FindCategory(SampleBudget.IncomeId)!.AddItem(new BudgetItem("Future Wage", 1_000m), null);

        return new BudgetArchive(2026, new Dictionary<int, BudgetSnapshot>
        {
            [2026] = year2026,
            [2027] = year2027
        });
    }

    private static ConnectedSetup CreateConnectedCustomizedPair(string tempDir, string name)
    {
        var localPath = Path.Combine(tempDir, name + "-local.json");
        var cachePath = Path.Combine(tempDir, name + "-cache.json");
        var tokenPath = Path.Combine(tempDir, name + "-token.bin");
        var keyPath = Path.Combine(tempDir, name + "-token.key");
        var settingsPath = Path.Combine(tempDir, name + "-settings.json");
        var localStore = new BudgetStore(localPath);
        var cacheStore = new BudgetStore(cachePath);
        var archive = CreateCustomizedArchive();
        localStore.Save(archive, stampLocalEdits: false);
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

    private static bool HasFactoryLivingSubcategories(BudgetSnapshot snapshot)
    {
        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId);
        var factory = SampleBudget.CreateEmpty().FindCategory(SampleBudget.LivingExpensesId);
        if (living is null || factory is null || living.Subcategories.Count != factory.Subcategories.Count)
        {
            return false;
        }

        for (var i = 0; i < factory.Subcategories.Count; i++)
        {
            var expected = factory.Subcategories[i];
            var actual = living.FindSubcategory(expected.Id);
            if (actual is null
                || !string.Equals(actual.Name, expected.Name, StringComparison.Ordinal)
                || !string.Equals(actual.FillHex, expected.FillHex, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(actual.AccentHex, expected.AccentHex, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        var extraId = FindSubcategoryId(living, "Pets extra");
        return extraId is null;
    }

    private static bool HasItemTombstone(BudgetArchive reset, BudgetArchive previous, string itemName)
    {
        var item = FindItem(previous, itemName);
        return item is not null && HasTombstone(reset, BudgetTombstone.ItemKind, item.Id);
    }

    private static bool HasTombstone(BudgetArchive archive, string kind, string id)
    {
        for (var i = 0; i < archive.Tombstones.Count; i++)
        {
            var tombstone = archive.Tombstones[i];
            if (string.Equals(tombstone.Kind, kind, StringComparison.Ordinal)
                && string.Equals(tombstone.Id, id, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string? FindSubcategoryId(BudgetCategory? category, string name)
    {
        if (category is null)
        {
            return null;
        }

        for (var i = 0; i < category.Subcategories.Count; i++)
        {
            if (string.Equals(category.Subcategories[i].Name, name, StringComparison.Ordinal))
            {
                return category.Subcategories[i].Id;
            }
        }

        return null;
    }

    private static BudgetItem? FindItem(BudgetArchive archive, string name)
    {
        var years = archive.GetYears();
        for (var y = 0; y < years.Count; y++)
        {
            var snapshot = archive.GetYear(years[y]);
            if (snapshot is null)
            {
                continue;
            }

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
            Console.WriteLine("PASS " + message);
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
