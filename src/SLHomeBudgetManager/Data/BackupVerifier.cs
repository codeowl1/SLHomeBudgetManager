using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.ViewModels;

namespace SLHomeBudgetManager.Data;

internal static class BackupVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-backup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var budgetPath = Path.Combine(tempDir, "budget.json");
        var backupPath = Path.Combine(tempDir, BudgetBackup.SuggestedFileName(new DateTime(2026, 12, 28)));

        try
        {
            failures += Expect(
                string.Equals(BudgetBackup.SuggestedFileName(new DateTime(2026, 12, 28)), "SLHomeBudget-Backup-2026-12-28.json", StringComparison.Ordinal),
                "suggested backup filename uses the requested date stamp");

            var store = new BudgetStore(budgetPath);
            var archive = store.LoadOrSeed();
            var snapshot = archive.ActiveSnapshot;
            failures += ModifyBudget(snapshot);
            store.Save(archive);

            var exportedJson = BudgetBackup.Serialize(archive);
            failures += Expect(exportedJson.Contains('\n', StringComparison.Ordinal), "backup JSON is pretty-printed");
            failures += Expect(exportedJson.Contains("\"subcategoriesEnabled\":", StringComparison.Ordinal), "backup JSON stores subcategory toggles");
            failures += Expect(exportedJson.Contains("\"activeYear\":", StringComparison.Ordinal), "backup JSON stores activeYear");
            BudgetBackup.WriteFile(backupPath, archive);
            failures += Expect(File.Exists(backupPath), "export writes the backup file");
            failures += Expect(File.ReadAllText(backupPath) == exportedJson, "exported file matches serialized archive");

            var expected = Capture(snapshot);
            snapshot.ClearAllItems();
            snapshot.Income.SetSubcategoriesEnabled(true);
            snapshot.FindCategory(SampleBudget.LivingExpensesId)!.SetSubcategoriesEnabled(false);
            snapshot.FindCategory(SampleBudget.DebtId)!.SetSubcategoriesEnabled(true);
            store.Save(archive);
            failures += Expect(BudgetBackup.CountItems(snapshot) == 0, "cleared budget has no items before restore");
            failures += Expect(snapshot.IncomeYearly == 0m && snapshot.OutgoingYearly == 0m, "cleared budget zeros totals before restore");

            failures += Expect(BudgetBackup.TryReadFile(backupPath, out var restored, out var restoreError), "valid backup file parses");
            failures += Expect(string.IsNullOrEmpty(restoreError), "valid backup file reports no error");
            failures += Expect(restored is not null, "valid backup file returns an archive");
            if (restored is not null)
            {
                failures += AssertMatches(expected, restored.ActiveSnapshot, "file restore");
            }

            var vmPath = Path.Combine(tempDir, "vm-budget.json");
            var vmStore = new BudgetStore(vmPath);
            var vmArchive = vmStore.LoadOrSeed();
            var vmSnapshot = vmArchive.ActiveSnapshot;
            failures += ModifyBudget(vmSnapshot);
            vmStore.Save(vmArchive);
            var vmExpected = Capture(vmSnapshot);
            var vm = new MainWindowViewModel(vmArchive, vmStore, checkForUpdatesOnStartup: false);
            vm.ShowPage(SampleBudget.IncomeId);
            failures += Expect(vm.ExportBackupToPath(backupPath), "view model exports the modified budget");
            vmSnapshot.ClearAllItems();
            vmSnapshot.FindCategory(SampleBudget.IncomeId)!.SetSubcategoriesEnabled(false);
            vmStore.Save(vmArchive);
            vm.ShowPage(MainWindowViewModel.DashboardPageId);

            failures += Expect(vm.TryPrepareBackupRestore(backupPath, out var prepareError), "view model accepts a valid backup");
            failures += Expect(string.IsNullOrEmpty(prepareError), "valid backup prepare reports no error");
            failures += Expect(vm.IsRestoreConfirmVisible, "valid backup opens the restore confirmation");
            failures += Expect(vm.RestoreConfirmMessage.Contains("SLHomeBudget-Backup-2026-12-28.json", StringComparison.Ordinal), "restore confirmation includes the filename");
            failures += Expect(vm.RestoreConfirmMessage.Contains("1 year, " + vmExpected.ItemCount + " items", StringComparison.Ordinal), "restore confirmation includes the year and item count");
            failures += Expect(BudgetBackup.CountItems(vmSnapshot) == 0, "preparing a restore leaves the current budget untouched");

            vm.ConfirmLoadBackupCommand.Execute(null);
            var restoredLive = vm.Snapshot;
            failures += Expect(!vm.IsRestoreConfirmVisible, "confirming restore closes the modal");
            failures += Expect(vm.BackupStatusText == "Restored 1 year, " + vmExpected.ItemCount + " items", "restore reports the restored year and item count");
            failures += AssertMatches(vmExpected, restoredLive, "view model restore");
            failures += Expect(!vm.IsSampleDataVisible, "restore clears the sample-data banner when the backup is not sample data");
            failures += Expect(vm.Dashboard.Income.YearlyText == MoneyMath.Format(vmExpected.IncomeYearly), "restore refreshes dashboard income");
            failures += Expect(vm.CategoryPage is null, "restore from dashboard stays on dashboard");
            failures += AssertMatches(vmExpected, new BudgetStore(vmPath).LoadOrSeed().ActiveSnapshot, "budget.json after restore");

            vm.ShowPage(SampleBudget.LivingExpensesId);
            failures += Expect(vm.CategoryPage is not null, "living expenses tab opens after restore");
            failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.SubcategoriesEnabled == vmExpected.LivingSubcategoriesEnabled, "living expenses tab keeps restored subcategory toggle");
            failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.VisibleLines.Count == restoredLive.FindCategory(SampleBudget.LivingExpensesId)!.ItemCount, "living expenses tab shows restored items while flattened");

            vm.ShowPage(SampleBudget.IncomeId);
            failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.SubcategoriesEnabled, "income tab keeps restored subcategory toggle");
            failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.FindVisibleSection("wages") is not null, "income tab shows restored wages subcategory");

            vm.ShowPage(SampleBudget.DebtId);
            failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.SubcategoriesEnabled, "debt tab keeps restored subcategory toggle");
            vm.ShowPage(SampleBudget.SavingsId);
            failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.SubcategoriesEnabled, "savings tab keeps restored subcategory toggle");
            vm.ShowPage(SampleBudget.CharityId);
            failures += Expect(vm.CategoryPage is not null && !vm.CategoryPage.SubcategoriesEnabled, "charity tab keeps restored subcategory toggle");
            vm.ShowPage(SampleBudget.EntertainmentId);
            failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.SubcategoriesEnabled, "entertainment tab keeps restored subcategory toggle");

            var currentJson = File.ReadAllText(vmPath);
            var corruptPath = Path.Combine(tempDir, "corrupt-backup.json");
            File.WriteAllText(corruptPath, "{ this is not json");
            failures += Expect(!BudgetBackup.TryReadFile(corruptPath, out var corruptSnapshot, out var corruptError), "corrupt JSON is rejected");
            failures += Expect(corruptSnapshot is null, "corrupt JSON returns no snapshot");
            failures += Expect(!string.IsNullOrWhiteSpace(corruptError), "corrupt JSON reports an error");

            var beforeCorruptIncome = restoredLive.IncomeYearly;
            var beforeCorruptCount = BudgetBackup.CountItems(restoredLive);
            failures += Expect(!vm.TryPrepareBackupRestore(corruptPath, out var vmCorruptError), "view model rejects corrupt JSON");
            failures += Expect(!string.IsNullOrWhiteSpace(vmCorruptError), "view model reports corrupt JSON");
            failures += Expect(!vm.IsRestoreConfirmVisible, "corrupt JSON does not open the restore confirmation");
            failures += Expect(vm.BackupStatusIsError, "corrupt JSON shows an error in the backup card");
            failures += Expect(vm.Snapshot.IncomeYearly == beforeCorruptIncome, "corrupt JSON leaves income unchanged");
            failures += Expect(BudgetBackup.CountItems(vm.Snapshot) == beforeCorruptCount, "corrupt JSON leaves items unchanged");
            failures += Expect(File.ReadAllText(vmPath) == currentJson, "corrupt JSON leaves budget.json unchanged");

            var missingPath = Path.Combine(tempDir, "missing-categories.json");
            File.WriteAllText(missingPath, """
                {
                  "version": 3,
                  "title": "Incomplete",
                  "isSampleData": false,
                  "categories": [
                    { "id": "income", "items": [], "subcategories": [] }
                  ]
                }
                """);
            failures += Expect(!BudgetBackup.TryReadFile(missingPath, out _, out var missingError), "backup missing required categories is rejected");
            failures += Expect(missingError.Contains("required budget data", StringComparison.Ordinal), "missing categories reports a clear error");
            failures += Expect(!vm.TryPrepareBackupRestore(missingPath, out _), "view model rejects a backup missing required categories");
            failures += Expect(BudgetBackup.CountItems(vm.Snapshot) == vmExpected.ItemCount, "missing categories leaves restored items in place");
            failures += Expect(vm.Snapshot.IncomeYearly == vmExpected.IncomeYearly, "missing categories leaves restored income in place");

            var unreadablePath = Path.Combine(tempDir, "missing-file.json");
            failures += Expect(!BudgetBackup.TryReadFile(unreadablePath, out _, out var unreadableError), "missing backup file is rejected");
            failures += Expect(unreadableError.Contains("Could not read", StringComparison.Ordinal), "missing backup file reports a read error");

            failures += VerifyMultiYearRoundTrip(tempDir);
            failures += VerifySingleYearBackupCompatibility(tempDir);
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
            Console.WriteLine("Backup verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " backup verification check(s) failed.");
        return 1;
    }

    private static int ModifyBudget(BudgetSnapshot snapshot)
    {
        var failures = 0;
        var income = snapshot.FindCategory(SampleBudget.IncomeId)
            ?? throw new InvalidOperationException("Income missing.");
        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        var debt = snapshot.FindCategory(SampleBudget.DebtId)
            ?? throw new InvalidOperationException("Debt missing.");
        var savings = snapshot.FindCategory(SampleBudget.SavingsId)
            ?? throw new InvalidOperationException("Savings missing.");
        var charity = snapshot.FindCategory(SampleBudget.CharityId)
            ?? throw new InvalidOperationException("Charity missing.");
        var entertainment = snapshot.FindCategory(SampleBudget.EntertainmentId)
            ?? throw new InvalidOperationException("Entertainment missing.");

        snapshot.DismissSampleData();
        income.SetSubcategoriesEnabled(true);
        var wages = income.AddSubcategory("Wages", "#D9EAD3", "#5B8A4A");
        var john = FindItemByName(income, "John Doe Wage")
            ?? throw new InvalidOperationException("John Doe Wage missing.");
        failures += Expect(income.UpdateItem(john.Id, "Backup Wage", 90_000m, BudgetPeriod.Yearly, wages.Id), "backup fixture edits income");
        income.AddItem(BudgetItem.FromInput("Side Gig", 40m, BudgetPeriod.Weekly), wages.Id);

        living.AddSubcategory("Pets", "#D4EFE4", "#3D8A6E");
        living.AddItem(BudgetItem.FromInput("Backup Filter", 120m, BudgetPeriod.Yearly), "house-utilities");
        living.SetSubcategoriesEnabled(false);

        debt.SetSubcategoriesEnabled(true);
        var loans = debt.AddSubcategory("Loans", "#F8EFC4", "#B59A3A");
        debt.AddItem(BudgetItem.FromInput("Backup Loan", 15m, BudgetPeriod.Monthly), loans.Id);

        savings.SetSubcategoriesEnabled(true);
        savings.AddSubcategory("Emergency", "#CFE2F3", "#4F7FA8");
        charity.SetSubcategoriesEnabled(false);
        entertainment.SetSubcategoriesEnabled(true);
        entertainment.AddSubcategory("Streaming", "#E6B8AF", "#B56A5C");

        snapshot.Recalculate();
        failures += Expect(!snapshot.IsSampleData, "backup fixture clears sample data");
        failures += Expect(income.SubcategoriesEnabled, "backup fixture enables income subcategories");
        failures += Expect(!living.SubcategoriesEnabled, "backup fixture disables living expenses subcategories");
        failures += Expect(debt.SubcategoriesEnabled, "backup fixture enables debt subcategories");
        failures += Expect(savings.SubcategoriesEnabled, "backup fixture enables savings subcategories");
        failures += Expect(!charity.SubcategoriesEnabled, "backup fixture keeps charity subcategories off");
        failures += Expect(entertainment.SubcategoriesEnabled, "backup fixture enables entertainment subcategories");
        return failures;
    }

    private static BudgetCapture Capture(BudgetSnapshot snapshot)
    {
        var categories = new List<CategoryCapture>(6)
        {
            CaptureCategory(snapshot.Income)
        };
        for (var i = 0; i < snapshot.OutgoingCategories.Count; i++)
        {
            categories.Add(CaptureCategory(snapshot.OutgoingCategories[i]));
        }

        return new BudgetCapture(
            snapshot.Title,
            snapshot.IsSampleData,
            snapshot.IncomeYearly,
            snapshot.OutgoingYearly,
            snapshot.RemainingYearly,
            BudgetBackup.CountItems(snapshot),
            snapshot.FindCategory(SampleBudget.LivingExpensesId)!.SubcategoriesEnabled,
            snapshot.FindCategory(SampleBudget.LivingExpensesId)!.Subcategories.Count,
            categories);
    }

    private static CategoryCapture CaptureCategory(BudgetCategory category)
    {
        var items = new List<ItemCapture>();
        AddItems(items, category.Items, subcategoryId: null, subcategoryName: null);
        var subcategories = new List<SubcategoryCapture>(category.Subcategories.Count);
        for (var i = 0; i < category.Subcategories.Count; i++)
        {
            var subcategory = category.Subcategories[i];
            subcategories.Add(new SubcategoryCapture(
                subcategory.Id,
                subcategory.Name,
                subcategory.FillHex,
                subcategory.AccentHex,
                subcategory.ItemCount));
            AddItems(items, subcategory.Items, subcategory.Id, subcategory.Name);
        }

        items.Sort(static (left, right) => string.CompareOrdinal(left.Id, right.Id));
        return new CategoryCapture(
            category.Id,
            category.SubcategoriesEnabled,
            category.YearlyAmount,
            items,
            subcategories);
    }

    private static void AddItems(
        List<ItemCapture> target,
        IReadOnlyList<BudgetItem> items,
        string? subcategoryId,
        string? subcategoryName)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            target.Add(new ItemCapture(
                item.Id,
                item.Name,
                item.InputAmount,
                item.InputPeriod,
                subcategoryId ?? item.SubcategoryId,
                subcategoryName ?? item.SubcategoryName));
        }
    }

    private static int AssertMatches(BudgetCapture expected, BudgetSnapshot actual, string prefix)
    {
        var failures = 0;
        failures += Expect(actual.Title == expected.Title, prefix + " keeps title");
        failures += Expect(actual.IsSampleData == expected.IsSampleData, prefix + " keeps sample-data flag");
        failures += Expect(actual.IncomeYearly == expected.IncomeYearly, prefix + " keeps income yearly");
        failures += Expect(actual.OutgoingYearly == expected.OutgoingYearly, prefix + " keeps outgoing yearly");
        failures += Expect(actual.RemainingYearly == expected.RemainingYearly, prefix + " keeps remaining yearly");
        failures += Expect(BudgetBackup.CountItems(actual) == expected.ItemCount, prefix + " keeps item count");
        failures += Expect(actual.OutgoingCategories.Count == 5, prefix + " keeps five outgoing categories");

        var actualCapture = Capture(actual);
        failures += Expect(actualCapture.Categories.Count == expected.Categories.Count, prefix + " keeps category count");
        var count = Math.Min(actualCapture.Categories.Count, expected.Categories.Count);
        for (var i = 0; i < count; i++)
        {
            failures += AssertCategory(expected.Categories[i], actualCapture.Categories[i], prefix);
        }

        return failures;
    }

    private static int AssertCategory(CategoryCapture expected, CategoryCapture actual, string prefix)
    {
        var failures = 0;
        var label = prefix + " " + expected.Id;
        failures += Expect(actual.Id == expected.Id, label + " keeps category id");
        failures += Expect(actual.SubcategoriesEnabled == expected.SubcategoriesEnabled, label + " keeps subcategory toggle");
        failures += Expect(actual.YearlyAmount == expected.YearlyAmount, label + " keeps yearly amount");
        failures += Expect(actual.Subcategories.Count == expected.Subcategories.Count, label + " keeps subcategory count");
        failures += Expect(actual.Items.Count == expected.Items.Count, label + " keeps item count");

        var subcategoryCount = Math.Min(actual.Subcategories.Count, expected.Subcategories.Count);
        for (var i = 0; i < subcategoryCount; i++)
        {
            var expectedSub = expected.Subcategories[i];
            var actualSub = actual.Subcategories[i];
            failures += Expect(actualSub.Id == expectedSub.Id, label + " keeps subcategory id " + expectedSub.Id);
            failures += Expect(actualSub.Name == expectedSub.Name, label + " keeps subcategory name " + expectedSub.Id);
            failures += Expect(actualSub.FillHex == expectedSub.FillHex, label + " keeps subcategory fill " + expectedSub.Id);
            failures += Expect(actualSub.AccentHex == expectedSub.AccentHex, label + " keeps subcategory accent " + expectedSub.Id);
            failures += Expect(actualSub.ItemCount == expectedSub.ItemCount, label + " keeps subcategory item count " + expectedSub.Id);
        }

        var itemCount = Math.Min(actual.Items.Count, expected.Items.Count);
        for (var i = 0; i < itemCount; i++)
        {
            var expectedItem = expected.Items[i];
            var actualItem = actual.Items[i];
            failures += Expect(actualItem.Id == expectedItem.Id, label + " keeps item id " + expectedItem.Name);
            failures += Expect(actualItem.Name == expectedItem.Name, label + " keeps item name " + expectedItem.Name);
            failures += Expect(actualItem.Amount == expectedItem.Amount, label + " keeps item amount " + expectedItem.Name);
            failures += Expect(actualItem.Period == expectedItem.Period, label + " keeps item period " + expectedItem.Name);
            failures += Expect(actualItem.SubcategoryId == expectedItem.SubcategoryId, label + " keeps item subcategory id " + expectedItem.Name);
            failures += Expect(actualItem.SubcategoryName == expectedItem.SubcategoryName, label + " keeps item subcategory name " + expectedItem.Name);
        }

        return failures;
    }

    private static int VerifyMultiYearRoundTrip(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "multi-year-budget.json");
        var backupPath = Path.Combine(tempDir, "multi-year-backup.json");
        var archive = SampleBudget.CreateHistoryPreview();
        var store = new BudgetStore(path);
        store.Save(archive);

        BudgetBackup.WriteFile(backupPath, archive);
        var json = File.ReadAllText(backupPath);
        failures += Expect(json.Contains("\"activeYear\": 2028", StringComparison.Ordinal), "multi-year backup stores activeYear");
        failures += Expect(json.Contains("\"2026\":", StringComparison.Ordinal), "multi-year backup stores 2026");
        failures += Expect(json.Contains("\"2027\":", StringComparison.Ordinal), "multi-year backup stores 2027");
        failures += Expect(json.Contains("\"2028\":", StringComparison.Ordinal), "multi-year backup stores 2028");

        failures += Expect(BudgetBackup.TryReadFile(backupPath, out var restored, out var error), "multi-year backup parses");
        failures += Expect(string.IsNullOrEmpty(error), "multi-year backup reports no error");
        failures += Expect(restored is not null && restored.YearCount == 3, "multi-year backup restores three years");
        failures += Expect(restored is not null && restored.ActiveYear == 2028, "multi-year backup restores active year");
        if (restored is not null)
        {
            failures += Expect(restored.GetYear(2026)!.IncomeYearly == archive.GetYear(2026)!.IncomeYearly, "multi-year restore keeps 2026 income");
            failures += Expect(restored.GetYear(2028)!.IncomeYearly == archive.GetYear(2028)!.IncomeYearly, "multi-year restore keeps 2028 income");
            failures += Expect(
                restored.GetYear(2027)!.FindCategory(SampleBudget.LivingExpensesId)!.SubcategoriesEnabled,
                "multi-year restore keeps living subcategory toggle");
        }

        var vmPath = Path.Combine(tempDir, "multi-year-vm.json");
        var vmStore = new BudgetStore(vmPath);
        vmStore.Save(SampleBudget.CreateArchive());
        var vm = new MainWindowViewModel(vmStore.LoadOrSeed(), vmStore, checkForUpdatesOnStartup: false);
        var itemCount = BudgetBackup.CountItems(archive);
        failures += Expect(vm.TryPrepareBackupRestore(backupPath, out _), "view model accepts a multi-year backup");
        failures += Expect(vm.RestoreConfirmMessage.Contains("3 years, " + itemCount + " items", StringComparison.Ordinal), "multi-year restore confirmation includes year and item counts");
        vm.ConfirmLoadBackupCommand.Execute(null);
        failures += Expect(vm.Archive.YearCount == 3, "view model restore keeps three years");
        failures += Expect(vm.Archive.ActiveYear == 2028, "view model restore keeps active year 2028");
        failures += Expect(vm.BackupStatusText == "Restored 3 years, " + itemCount + " items", "multi-year restore reports year and item counts");
        failures += Expect(new BudgetStore(vmPath).LoadOrSeed().YearCount == 3, "budget.json after multi-year restore keeps three years");
        return failures;
    }

    private static int VerifySingleYearBackupCompatibility(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "legacy-v013-backup.json");
        File.WriteAllText(path, """
            {
              "version": 3,
              "title": "Budget Summary",
              "isSampleData": false,
              "categories": [
                {
                  "id": "income",
                  "subcategoriesEnabled": false,
                  "items": [
                    { "id": "john", "name": "John Doe Wage", "amount": 88400.00, "period": "Yearly" },
                    { "id": "jane", "name": "Jane Doe Wage", "amount": 31200.00, "period": "Yearly" }
                  ],
                  "subcategories": []
                },
                {
                  "id": "living-expenses",
                  "subcategoriesEnabled": true,
                  "items": [],
                  "subcategories": [
                    { "id": "house-utilities", "name": "House & Utilities", "fillHex": "#D9EAD3", "accentHex": "#5B8A4A", "items": [ { "id": "rates", "name": "Rates", "amount": 2632.00, "period": "Yearly" } ] },
                    { "id": "insurance", "name": "Insurance", "fillHex": "#CFE2F3", "accentHex": "#4F7FA8", "items": [ { "id": "house-ins", "name": "House Insurance", "amount": 1335.44, "period": "Yearly" } ] },
                    { "id": "vehicles", "name": "Vehicles", "fillHex": "#D0E0E3", "accentHex": "#4F7C84", "items": [] },
                    { "id": "internet", "name": "Internet", "fillHex": "#D9EAD3", "accentHex": "#5B8A4A", "items": [] },
                    { "id": "food", "name": "Food", "fillHex": "#FCE5CD", "accentHex": "#C4843A", "items": [] },
                    { "id": "dogs", "name": "Dogs", "fillHex": "#E6B8AF", "accentHex": "#B56A5C", "items": [] },
                    { "id": "dental-medical", "name": "Dental / Medical", "fillHex": "#D9D2E9", "accentHex": "#7A6BA8", "items": [] },
                    { "id": "supplements", "name": "Supplements", "fillHex": "#C9DAF8", "accentHex": "#4F73B5", "items": [] }
                  ]
                },
                { "id": "debt", "subcategoriesEnabled": false, "items": [ { "id": "mortgage", "name": "Mortgage", "amount": 52000.00, "period": "Yearly" } ], "subcategories": [] },
                { "id": "savings", "subcategoriesEnabled": false, "items": [], "subcategories": [] },
                { "id": "charity", "subcategoriesEnabled": false, "items": [], "subcategories": [] },
                { "id": "entertainment", "subcategoriesEnabled": false, "items": [], "subcategories": [] }
              ]
            }
            """);

        failures += Expect(BudgetBackup.TryReadFile(path, out var restored, out var error), "v0.1.13 single-year backup parses");
        failures += Expect(string.IsNullOrEmpty(error), "v0.1.13 single-year backup reports no error");
        failures += Expect(restored is not null && restored.YearCount == 1, "v0.1.13 single-year backup restores one year");
        failures += Expect(restored is not null && restored.ActiveYear == BudgetArchive.CurrentCalendarYear, "v0.1.13 single-year backup migrates into the current year");
        if (restored is not null)
        {
            failures += Expect(restored.ActiveSnapshot.IncomeYearly == 119_600.00m, "v0.1.13 single-year backup keeps income");
            failures += Expect(BudgetBackup.CountItems(restored) == 5, "v0.1.13 single-year backup keeps item count");
            failures += Expect(
                restored.ActiveSnapshot.FindCategory(SampleBudget.LivingExpensesId)!.SubcategoriesEnabled,
                "v0.1.13 single-year backup keeps living subcategory toggle");
        }

        var vmPath = Path.Combine(tempDir, "legacy-v013-vm.json");
        var vmStore = new BudgetStore(vmPath);
        var vm = new MainWindowViewModel(vmStore.LoadOrSeed(), vmStore, checkForUpdatesOnStartup: false);
        failures += Expect(vm.TryPrepareBackupRestore(path, out _), "view model accepts a v0.1.13 single-year backup");
        failures += Expect(vm.RestoreConfirmMessage.Contains("1 year, 5 items", StringComparison.Ordinal), "single-year restore confirmation includes year and item counts");
        vm.ConfirmLoadBackupCommand.Execute(null);
        failures += Expect(vm.Archive.YearCount == 1, "single-year restore leaves one yearly snapshot");
        failures += Expect(vm.Snapshot.IncomeYearly == 119_600.00m, "single-year restore applies income");
        return failures;
    }

    private static BudgetItem? FindItemByName(BudgetCategory category, string name)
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

    private static int Expect(bool condition, string name)
    {
        if (condition)
        {
            Console.WriteLine("PASS " + name);
            return 0;
        }

        Console.Error.WriteLine("FAIL " + name);
        return 1;
    }

    private sealed record BudgetCapture(
        string Title,
        bool IsSampleData,
        decimal IncomeYearly,
        decimal OutgoingYearly,
        decimal RemainingYearly,
        int ItemCount,
        bool LivingSubcategoriesEnabled,
        int LivingSubcategoryCount,
        List<CategoryCapture> Categories);

    private sealed record CategoryCapture(
        string Id,
        bool SubcategoriesEnabled,
        decimal YearlyAmount,
        List<ItemCapture> Items,
        List<SubcategoryCapture> Subcategories);

    private sealed record SubcategoryCapture(
        string Id,
        string Name,
        string FillHex,
        string AccentHex,
        int ItemCount);

    private sealed record ItemCapture(
        string Id,
        string Name,
        decimal Amount,
        BudgetPeriod Period,
        string? SubcategoryId,
        string? SubcategoryName);
}
