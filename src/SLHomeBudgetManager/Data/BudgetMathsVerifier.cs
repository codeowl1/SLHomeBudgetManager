using System.Globalization;
using Avalonia;
using Avalonia.Headless;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.Sync;
using SLHomeBudgetManager.Sync.Drive;
using SLHomeBudgetManager.ViewModels;

namespace SLHomeBudgetManager.Data;

internal static class BudgetMathsVerifier
{
    private static readonly CultureInfo UsCulture = CultureInfo.GetCultureInfo("en-US");

    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-budget-maths-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();

        try
        {
            failures += VerifyIndependentFixtureTotals();
            failures += VerifyDisplayedScreens(tempDir);
            failures += VerifyMutationsKeepDisplaysCorrect(tempDir);
            failures += VerifyEmptyAndRounding(tempDir);
            failures += VerifyHistoryEdges(tempDir);
            failures += VerifySaveReloadBackupAndSync(tempDir);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL budget maths verifier crashed: " + ex);
            failures++;
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch (IOException) { }
        }

        if (failures == 0)
        {
            Console.WriteLine("Budget maths verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " budget maths verification check(s) failed.");
        return 1;
    }

    private static int VerifyIndependentFixtureTotals()
    {
        var failures = 0;
        var snapshot = CreateFixture();
        var expected = Expected.FromSnapshot(snapshot);

        failures += Expect(Ref.Yearly(100.01m, BudgetPeriod.Weekly) == 5200.52m, "hand yearly: weekly 100.01 is 5200.52");
        failures += Expect(Ref.Yearly(200.03m, BudgetPeriod.Fortnightly) == 5200.78m, "hand yearly: fortnightly 200.03 is 5200.78");
        failures += Expect(Ref.Yearly(50.07m, BudgetPeriod.Monthly) == 600.84m, "hand yearly: monthly 50.07 is 600.84");
        failures += Expect(Ref.Yearly(600.11m, BudgetPeriod.Yearly) == 600.11m, "hand yearly: yearly 600.11 stays 600.11");
        failures += Expect(expected.IncomeYearly == 11602.25m, "hand income yearly is 11602.25");
        failures += Expect(expected.CategoryYearly[SampleBudget.LivingExpensesId] == 5180.70m, "hand living yearly is 5180.70");
        failures += Expect(expected.OutgoingYearly == 6313.61m, "hand outgoing yearly is 6313.61");
        failures += Expect(expected.RemainingYearly == 5288.64m, "hand remaining yearly is 5288.64");

        failures += ExpectSnapshot(snapshot, expected, "fixture");
        failures += Expect(Ref.Format(11602.25m / 52m) == "$223.12", "hand weekly income formats to $223.12");
        failures += Expect(Ref.Format(-12.5m) == "-$12.50", "hand negative money formats with a leading minus");
        failures += Expect(Ref.Share(3643.24m, 5180.70m) == 70.3m, "hand living house share rounds to 70.3");
        return failures;
    }

    private static int VerifyDisplayedScreens(string tempDir)
    {
        var failures = 0;
        var vm = CreateViewModel(tempDir, "screens", CreateArchive());
        var expected = Expected.FromSnapshot(vm.Snapshot);

        failures += ExpectDashboard(vm, expected, BudgetPeriod.Weekly, "weekly dashboard");
        vm.SelectPeriodCommand.Execute("Fortnightly");
        failures += ExpectDashboard(vm, expected, BudgetPeriod.Fortnightly, "fortnightly dashboard");
        vm.SelectPeriodCommand.Execute("Monthly");
        failures += ExpectDashboard(vm, expected, BudgetPeriod.Monthly, "monthly dashboard");
        vm.SelectPeriodCommand.Execute("Yearly");
        failures += ExpectDashboard(vm, expected, BudgetPeriod.Yearly, "yearly dashboard");
        vm.SelectPeriodCommand.Execute("Weekly");

        failures += ExpectCategoryPages(vm, expected, "fixture category pages");
        failures += ExpectEditorPreview(vm, "editor preview");
        failures += ExpectHistorySingleYear(vm, "single-year history");
        return failures;
    }

    private static int VerifyMutationsKeepDisplaysCorrect(string tempDir)
    {
        var failures = 0;
        var vm = CreateViewModel(tempDir, "mutations", CreateArchive());

        vm.ShowPage(SampleBudget.IncomeId);
        var income = RequirePage(vm);
        income.BeginAdd();
        income.Editor.Name = "Side gig";
        income.Editor.AmountText = "10.01";
        income.Editor.SelectPeriodCommand.Execute("Weekly");
        SelectSubcategory(income.Editor, "wages");
        failures += Expect(income.Editor.PreviewWeekly == "$10.01", "add preview weekly matches the typed weekly amount");
        failures += Expect(income.Editor.PreviewYearly == "$520.52", "add preview yearly is 10.01 * 52");
        income.Editor.SaveCommand.Execute(null);
        failures += ExpectDisplays(vm, "after add");

        var added = FindItem(vm.Snapshot, SampleBudget.IncomeId, "Side gig");
        failures += Expect(added is not null, "added income item exists");
        if (added is not null)
        {
            income = RequirePage(vm);
            income.EditItemCommand.Execute(added.Id);
            income.Editor.AmountText = "11.11";
            income.Editor.SaveCommand.Execute(null);
            failures += ExpectDisplays(vm, "after edit");
        }

        vm.ShowPage(SampleBudget.LivingExpensesId);
        var living = RequirePage(vm);
        var rent = FindItem(vm.Snapshot, SampleBudget.LivingExpensesId, "Rent");
        var groceries = FindItem(vm.Snapshot, SampleBudget.LivingExpensesId, "Groceries");
        failures += Expect(rent is not null && groceries is not null, "living fixture has rent and groceries for previous/next");
        if (rent is not null && groceries is not null)
        {
            living.EditItemCommand.Execute(rent.Id);
            living.Editor.AmountText = "251.13";
            living.NextItemCommand.Execute(null);
            failures += Expect(living.Editor.IsOpen && living.Editor.ItemId == groceries.Id, "next commits rent and opens groceries");
            living.Editor.AmountText = "13.34";
            living.PreviousItemCommand.Execute(null);
            failures += ExpectDisplays(vm, "after previous/next commits");
            living.Editor.CancelCommand.Execute(null);
        }

        living = RequirePage(vm);
        var misc = FindItem(vm.Snapshot, SampleBudget.LivingExpensesId, "Misc");
        failures += Expect(misc is not null, "unassigned living item exists before move");
        if (misc is not null)
        {
            living.EditItemCommand.Execute(misc.Id);
            SelectSubcategory(living.Editor, "insurance");
            living.Editor.SaveCommand.Execute(null);
            failures += ExpectDisplays(vm, "after moving an item between subcategories");
        }

        living = RequirePage(vm);
        var insurance = FindItem(vm.Snapshot, SampleBudget.LivingExpensesId, "Insurance");
        failures += Expect(insurance is not null, "insurance item exists before bulk assign");
        if (insurance is not null)
        {
            living.ToggleSelectModeCommand.Execute(null);
            living.ToggleItemSelectCommand.Execute(insurance.Id);
            living.AssignSelectedCommand.Execute("house");
            failures += ExpectDisplays(vm, "after bulk assign");
        }

        living = RequirePage(vm);
        living.SearchText = "Rent";
        failures += Expect(living.VisibleSections.Count >= 1, "filter still shows the matching living section");
        failures += Expect(living.SubtotalYearlyText == Ref.Format(Expected.FromSnapshot(vm.Snapshot).CategoryYearly[SampleBudget.LivingExpensesId]), "filter keeps the full category yearly subtotal");
        var rentLine = FindVisibleLine(living, "Rent");
        failures += Expect(rentLine is not null && rentLine.YearlyText == Ref.Format(Ref.Yearly(251.13m, BudgetPeriod.Monthly)), "filtered rent row keeps its yearly amount");
        living.SearchText = string.Empty;
        failures += ExpectDisplays(vm, "after clearing the filter");

        living = RequirePage(vm);
        living.ToggleSubcategoriesCommand.Execute(null);
        failures += Expect(!living.SubcategoriesEnabled, "living subcategories can be turned off");
        failures += Expect(living.VisibleLines.Count == vm.Snapshot.FindCategory(SampleBudget.LivingExpensesId)!.ItemCount, "flat living list shows every item");
        failures += ExpectDisplays(vm, "after turning living subcategories off");
        living.ToggleSubcategoriesCommand.Execute(null);
        failures += ExpectDisplays(vm, "after turning living subcategories back on");

        var deleteTarget = FindItem(vm.Snapshot, SampleBudget.IncomeId, "Side gig");
        vm.ShowPage(SampleBudget.IncomeId);
        income = RequirePage(vm);
        if (deleteTarget is not null)
        {
            income.RequestDeleteCommand.Execute(deleteTarget.Id);
            income.ConfirmDeleteCommand.Execute(null);
            failures += ExpectDisplays(vm, "after delete");
        }

        vm.ShowPage(MainWindowViewModel.DashboardPageId);
        vm.SelectPeriodCommand.Execute("Monthly");
        failures += ExpectDashboard(vm, Expected.FromSnapshot(vm.Snapshot), BudgetPeriod.Monthly, "dashboard after period switch");
        vm.SelectPeriodCommand.Execute("Weekly");

        vm.OpenNewYearCommand.Execute(null);
        vm.NewYearText = "2027";
        vm.ChooseCopyYearCommand.Execute(null);
        vm.ConfirmNewYearCommand.Execute(null);
        failures += Expect(vm.Archive.ActiveYear == 2027, "copying the current year opens 2027");
        failures += ExpectDisplays(vm, "after switching to copied 2027");
        vm.SelectYearCommand.Execute(2026);
        failures += Expect(vm.Archive.ActiveYear == 2026, "year switch returns to 2026");
        failures += ExpectDisplays(vm, "after switching back to 2026");
        return failures;
    }

    private static int VerifyEmptyAndRounding(string tempDir)
    {
        var failures = 0;
        var empty = CreateEmptySnapshot();
        var emptyVm = CreateViewModel(tempDir, "empty", BudgetArchive.FromSingleYear(empty, 2026));
        var emptyExpected = Expected.FromSnapshot(emptyVm.Snapshot);
        failures += Expect(emptyExpected.IncomeYearly == 0m && emptyExpected.OutgoingYearly == 0m && emptyExpected.RemainingYearly == 0m, "empty budget totals are zero");
        failures += ExpectDashboard(emptyVm, emptyExpected, BudgetPeriod.Weekly, "empty dashboard");
        failures += Expect(emptyVm.Dashboard.SurplusNote == "Income exactly covers outgoing.", "empty dashboard uses the exact-cover note");
        failures += ExpectCategoryPages(emptyVm, emptyExpected, "empty category pages");
        for (var i = 0; i < emptyVm.Dashboard.OutgoingCategories.Count; i++)
        {
            failures += Expect(emptyVm.Dashboard.OutgoingCategories[i].ShareText == "0.0%", "empty outgoing share is 0.0%");
        }

        var rounding = CreateEmptySnapshot();
        rounding.Income.AddItem(Item("tiny", "Tiny wage", 0.01m, BudgetPeriod.Monthly), subcategoryId: null);
        rounding.FindCategory(SampleBudget.CharityId)!.AddItem(Item("half-cent", "Half cent gift", 0.005m, BudgetPeriod.Yearly), subcategoryId: null);
        rounding.Recalculate();
        var roundingVm = CreateViewModel(tempDir, "rounding", BudgetArchive.FromSingleYear(rounding, 2026));
        var tiny = FindItem(roundingVm.Snapshot, SampleBudget.IncomeId, "Tiny wage");
        failures += Expect(tiny is not null && tiny.YearlyAmount == 0.12m, "monthly 0.01 stores yearly 0.12");
        roundingVm.ShowPage(SampleBudget.IncomeId);
        var tinyLine = FindVisibleLine(RequirePage(roundingVm), "Tiny wage");
        failures += Expect(tinyLine is not null && tinyLine.WeeklyText == "$0.00", "0.12 yearly displays as $0.00 weekly");
        failures += Expect(tinyLine is not null && tinyLine.MonthlyText == "$0.01", "0.12 yearly displays as $0.01 monthly");
        failures += Expect(tinyLine is not null && tinyLine.YearlyText == "$0.12", "0.12 yearly displays as $0.12");
        roundingVm.ShowPage(SampleBudget.CharityId);
        var halfLine = FindVisibleLine(RequirePage(roundingVm), "Half cent gift");
        failures += Expect(halfLine is not null && halfLine.YearlyText == "$0.01", "half-cent yearly amount rounds away from zero to $0.01");
        failures += Expect(roundingVm.Dashboard.Income.YearlyText == "$0.12", "rounding dashboard income yearly is $0.12");
        failures += Expect(roundingVm.Dashboard.Outgoing.YearlyText == "$0.01", "rounding dashboard outgoing yearly uses away-from-zero cents");
        failures += Expect(roundingVm.Snapshot.RemainingYearly == 0.115m, "rounding remaining yearly is 0.12 minus 0.005");
        failures += Expect(roundingVm.Dashboard.Remaining.YearlyText == "$0.12", "rounding remaining yearly 0.115 displays as $0.12");
        failures += ExpectDisplays(roundingVm, "rounding fixture displays");
        return failures;
    }

    private static int VerifyHistoryEdges(string tempDir)
    {
        var failures = 0;
        var year2026 = CreateFixture();
        year2026.FindCategory(SampleBudget.CharityId)!.AddItem(Item("zero-gift", "Zero gift", 0m, BudgetPeriod.Yearly), subcategoryId: null);
        year2026.Recalculate();

        var year2027 = year2026.Clone();
        FindItem(year2027, SampleBudget.IncomeId, "Weekly wage")!.Update("Weekly wage", 90.01m, BudgetPeriod.Weekly);
        FindItem(year2027, SampleBudget.CharityId, "Zero gift")!.Update("Zero gift", 25m, BudgetPeriod.Yearly);
        FindItem(year2027, SampleBudget.EntertainmentId, "Games")!.Update("Games", 1.11m, BudgetPeriod.Fortnightly);
        year2027.FindCategory(SampleBudget.DebtId)!.AddItem(Item("shock", "Shock debt", 20000m, BudgetPeriod.Yearly), subcategoryId: null);
        year2027.Recalculate();

        var year2028 = year2027.Clone();
        FindItem(year2028, SampleBudget.CharityId, "Zero gift")!.Update("Zero gift", 0m, BudgetPeriod.Yearly);
        year2028.Recalculate();

        var archive = new BudgetArchive(2026, new Dictionary<int, BudgetSnapshot>
        {
            [2026] = year2026,
            [2027] = year2027,
            [2028] = year2028
        });
        var vm = CreateViewModel(tempDir, "history", archive);
        vm.ShowPage(MainWindowViewModel.HistoryPageId);
        var history = vm.HistoryPage;
        var expected2026 = Expected.FromSnapshot(year2026);
        var expected2027 = Expected.FromSnapshot(year2027);
        var expected2028 = Expected.FromSnapshot(year2028);

        failures += Expect(expected2027.RemainingYearly < 0m, "2027 remaining is negative for the history edge case");
        failures += ExpectHistoryRow(history, "Total Income", expected2026.IncomeYearly, expected2027.IncomeYearly, expected2028.IncomeYearly, "overview income");
        failures += ExpectHistoryRow(history, "Total Remaining", expected2026.RemainingYearly, expected2027.RemainingYearly, expected2028.RemainingYearly, "overview remaining");

        history.ShowScope(HistoryViewModel.CategoriesScopeId);
        failures += ExpectHistoryRow(
            history,
            "Charity",
            expected2026.CategoryYearly[SampleBudget.CharityId],
            expected2027.CategoryYearly[SampleBudget.CharityId],
            expected2028.CategoryYearly[SampleBudget.CharityId],
            "charity category history");

        history.ShowScope(HistoryViewModel.ItemScopeId, SampleBudget.CharityId, "Zero gift");
        failures += ExpectHistoryRow(history, "Zero gift", 0m, 25m, 0m, "zero gift item history");
        var zeroRow = FindHistoryRow(history, "Zero gift");
        failures += Expect(zeroRow is not null && zeroRow.YearOverYear.Count == 2, "zero gift has two year-over-year changes");
        if (zeroRow is not null && zeroRow.YearOverYear.Count == 2)
        {
            failures += Expect(zeroRow.YearOverYear[0].DollarText == "+$25.00", "change from zero shows the dollar increase");
            failures += Expect(zeroRow.YearOverYear[0].PercentText == "n/a", "change from zero shows n/a percent");
            failures += Expect(zeroRow.YearOverYear[1].DollarText == "-$25.00", "return to zero shows the dollar decrease");
            failures += Expect(zeroRow.YearOverYear[1].PercentText == "-100.0%", "return to zero shows -100.0%");
        }

        history.ShowScope(HistoryViewModel.ItemScopeId, SampleBudget.EntertainmentId, "Games");
        var games = FindHistoryRow(history, "Games");
        failures += Expect(games is not null && games.YearOverYear.Count >= 1, "games history has a year-over-year change");
        if (games is not null && games.YearOverYear.Count >= 1)
        {
            var from = Ref.Yearly(3.33m, BudgetPeriod.Fortnightly);
            var to = Ref.Yearly(1.11m, BudgetPeriod.Fortnightly);
            failures += Expect(games.YearOverYear[0].DollarText == Ref.FormatDelta(to - from), "games decrease formats the dollar change");
            failures += Expect(games.YearOverYear[0].PercentText == Ref.FormatPercent((to - from) / from * 100m), "games decrease formats the percent change");
        }

        history.ShowScope(HistoryViewModel.OverviewScopeId);
        var remaining = FindHistoryRow(history, "Total Remaining");
        failures += Expect(remaining is not null && remaining.YearAmounts.Count == 3, "remaining history lists three years");
        if (remaining is not null && remaining.YearAmounts.Count == 3)
        {
            failures += Expect(remaining.YearAmounts[1].AmountText == Ref.Format(expected2027.RemainingYearly), "negative remaining history amount is formatted");
            failures += Expect(remaining.YearOverYear[0].PercentText.StartsWith('-') || remaining.YearOverYear[0].DollarText.StartsWith('-'), "remaining drop into shortfall is a decrease");
        }

        return failures;
    }

    private static int VerifySaveReloadBackupAndSync(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "persist.json");
        var store = new BudgetStore(path);
        var archive = CreateArchive();
        store.Save(archive);
        var vm = new MainWindowViewModel(store.LoadOrSeed(), store, checkForUpdatesOnStartup: false);
        vm.ShowPage(SampleBudget.DebtId);
        var debt = RequirePage(vm);
        debt.BeginAdd();
        debt.Editor.Name = "Saved loan";
        debt.Editor.AmountText = "8.88";
        debt.Editor.SelectPeriodCommand.Execute("Weekly");
        debt.Editor.SaveCommand.Execute(null);
        failures += ExpectDisplays(vm, "after save");

        var reloaded = new MainWindowViewModel(new BudgetStore(path).LoadOrSeed(), new BudgetStore(path), checkForUpdatesOnStartup: false);
        failures += ExpectDisplays(reloaded, "after reload");
        failures += Expect(FindItem(reloaded.Snapshot, SampleBudget.DebtId, "Saved loan") is not null, "reload keeps the saved loan");

        var backupPath = Path.Combine(tempDir, "maths-backup.json");
        failures += Expect(vm.ExportBackupToPath(backupPath), "maths fixture exports a backup");
        vm.Snapshot.ClearAllItems();
        vm.Snapshot.Recalculate();
        store.Save(vm.Archive);
        failures += Expect(vm.TryPrepareBackupRestore(backupPath, out _), "maths backup prepares a restore");
        vm.ConfirmLoadBackupCommand.Execute(null);
        failures += ExpectDisplays(vm, "after backup restore");
        failures += Expect(FindItem(vm.Snapshot, SampleBudget.DebtId, "Saved loan") is not null, "restore brings back the saved loan");

        var syncDir = Path.Combine(tempDir, "sync");
        Directory.CreateDirectory(syncDir);
        var localStore = new BudgetStore(Path.Combine(syncDir, "local.json"));
        var cacheStore = new BudgetStore(Path.Combine(syncDir, "cache.json"));
        var localArchive = CreateArchive();
        localStore.Save(localArchive);
        cacheStore.Save(localArchive, stampLocalEdits: false);
        var transport = new InMemoryDriveTransport();
        var coordinator = new DriveSyncCoordinator(
            localStore,
            cacheStore,
            new DriveTokenStore(Path.Combine(syncDir, "token.bin"), new LocalFileKeyTokenProtector(Path.Combine(syncDir, "token.key"))),
            Path.Combine(syncDir, "settings.json"));
        coordinator.AttachTransport(transport, "refresh-token", "scotty@example.com");
        coordinator.CreateSharedBudgetAsync(localArchive, CancellationToken.None).GetAwaiter().GetResult();

        var syncVm = new MainWindowViewModel(localArchive, localStore, checkForUpdatesOnStartup: false, coordinator);
        var remote = BudgetStore.ApplyDocument(BudgetStore.ToDocument(localArchive));
        FindItem(remote.ActiveSnapshot, SampleBudget.IncomeId, "Yearly other")!.Update("Yearly other", 700.11m, BudgetPeriod.Yearly);
        remote.ActiveSnapshot.Recalculate();
        transport.ReplaceJson(coordinator.FileId!, BudgetBackup.Serialize(remote));
        syncVm.SyncNowAsync().GetAwaiter().GetResult();
        failures += Expect(FindItem(syncVm.Snapshot, SampleBudget.IncomeId, "Yearly other")?.InputAmount == 700.11m, "sync applies the remote yearly income change");
        failures += ExpectDisplays(syncVm, "after applying synced changes");
        return failures;
    }

    private static int ExpectDisplays(MainWindowViewModel vm, string prefix)
    {
        var expected = Expected.FromSnapshot(vm.Snapshot);
        var failures = ExpectSnapshot(vm.Snapshot, expected, prefix);
        failures += ExpectDashboard(vm, expected, vm.SelectedPeriod, prefix + " dashboard");
        var pageId = vm.CurrentPageId;
        var focus = vm.CategoryPage?.FocusSubcategoryId;
        failures += ExpectCategoryPages(vm, expected, prefix + " category pages");
        if (string.Equals(pageId, MainWindowViewModel.HistoryPageId, StringComparison.Ordinal))
        {
            vm.ShowPage(MainWindowViewModel.HistoryPageId);
        }
        else if (string.Equals(pageId, MainWindowViewModel.DashboardPageId, StringComparison.Ordinal))
        {
            vm.ShowPage(MainWindowViewModel.DashboardPageId);
        }
        else
        {
            vm.ShowPage(pageId, focus);
        }

        return failures;
    }

    private static int ExpectSnapshot(BudgetSnapshot snapshot, Expected expected, string prefix)
    {
        var failures = 0;
        failures += Expect(snapshot.IncomeYearly == expected.IncomeYearly, prefix + " income yearly matches the independent total");
        failures += Expect(snapshot.OutgoingYearly == expected.OutgoingYearly, prefix + " outgoing yearly matches the independent total");
        failures += Expect(snapshot.RemainingYearly == expected.RemainingYearly, prefix + " remaining yearly is income minus outgoing");

        foreach (var pair in expected.ItemYearly)
        {
            var item = FindItemById(snapshot, pair.Key);
            failures += Expect(item is not null && item.YearlyAmount == pair.Value, prefix + " item " + pair.Key + " yearly matches independent conversion");
            if (item is not null)
            {
                failures += Expect(item.WeeklyAmount == Ref.Weekly(pair.Value), prefix + " item " + item.Name + " weekly is yearly / 52");
                failures += Expect(item.FortnightlyAmount == Ref.Fortnightly(pair.Value), prefix + " item " + item.Name + " fortnightly is yearly / 26");
                failures += Expect(item.MonthlyAmount == Ref.Monthly(pair.Value), prefix + " item " + item.Name + " monthly is yearly / 12");
            }
        }

        foreach (var pair in expected.CategoryYearly)
        {
            var category = snapshot.FindCategory(pair.Key);
            failures += Expect(category is not null && category.YearlyAmount == pair.Value, prefix + " category " + pair.Key + " yearly matches independent total");
        }

        foreach (var pair in expected.SubcategoryYearly)
        {
            var found = FindSubcategory(snapshot, pair.Key);
            failures += Expect(found is not null && found.YearlyAmount == pair.Value, prefix + " subcategory " + pair.Key + " yearly matches independent total");
        }

        return failures;
    }

    private static int ExpectDashboard(MainWindowViewModel vm, Expected expected, BudgetPeriod period, string prefix)
    {
        var failures = 0;
        var dashboard = vm.Dashboard;
        failures += Expect(dashboard.IncomeHero == Ref.Format(Ref.ForPeriod(expected.IncomeYearly, period)), prefix + " income hero");
        failures += Expect(dashboard.OutgoingHero == Ref.Format(Ref.ForPeriod(expected.OutgoingYearly, period)), prefix + " outgoing hero");
        failures += Expect(dashboard.RemainingHero == Ref.Format(Ref.ForPeriod(expected.RemainingYearly, period)), prefix + " remaining hero");
        failures += ExpectMetric(dashboard.Income, expected.IncomeYearly, prefix + " income card");
        failures += ExpectMetric(dashboard.Outgoing, expected.OutgoingYearly, prefix + " outgoing card");
        failures += ExpectMetric(dashboard.Remaining, expected.RemainingYearly, prefix + " remaining card");
        failures += ExpectRow(dashboard.IncomeRow, expected.IncomeYearly, prefix + " income summary row");
        failures += ExpectRow(dashboard.OutgoingRow, expected.OutgoingYearly, prefix + " outgoing summary row");
        failures += ExpectRow(dashboard.RemainingRow, expected.RemainingYearly, prefix + " remaining summary row");
        failures += Expect(dashboard.LivingWeeklyText == Ref.Format(Ref.Weekly(expected.CategoryYearly[SampleBudget.LivingExpensesId])), prefix + " living weekly text");
        failures += Expect(dashboard.LivingMonthlyText == Ref.Format(Ref.Monthly(expected.CategoryYearly[SampleBudget.LivingExpensesId])), prefix + " living monthly text");
        failures += Expect(dashboard.LivingYearlyText == Ref.Format(expected.CategoryYearly[SampleBudget.LivingExpensesId]), prefix + " living yearly text");
        failures += Expect(
            dashboard.SurplusNote == Ref.SummaryNote(Ref.Weekly(expected.RemainingYearly), expected.RemainingYearly),
            prefix + " surplus or shortfall note");

        failures += Expect(dashboard.OutgoingCategories.Count == 5, prefix + " shows five outgoing category rows");
        for (var i = 0; i < dashboard.OutgoingCategories.Count; i++)
        {
            var row = dashboard.OutgoingCategories[i];
            var yearly = expected.CategoryYearly[row.Id];
            failures += Expect(row.WeeklyText == Ref.Format(Ref.Weekly(yearly)), prefix + " " + row.Name + " weekly");
            failures += Expect(row.MonthlyText == Ref.Format(Ref.Monthly(yearly)), prefix + " " + row.Name + " monthly");
            failures += Expect(row.YearlyText == Ref.Format(yearly), prefix + " " + row.Name + " yearly");
            failures += Expect(row.SharePercent == Ref.Share(yearly, expected.OutgoingYearly), prefix + " " + row.Name + " share percent");
            failures += Expect(row.ShareText == Ref.Share(yearly, expected.OutgoingYearly).ToString("0.0", UsCulture) + "%", prefix + " " + row.Name + " share text");
        }

        var living = vm.Snapshot.FindCategory(SampleBudget.LivingExpensesId)!;
        if (living.SubcategoriesEnabled)
        {
            failures += Expect(dashboard.LivingSubcategories.Count == living.Subcategories.Count, prefix + " living subcategory card count");
            for (var i = 0; i < dashboard.LivingSubcategories.Count; i++)
            {
                var card = dashboard.LivingSubcategories[i];
                var yearly = expected.SubcategoryYearly[card.Id];
                failures += Expect(card.WeeklyText == Ref.Format(Ref.Weekly(yearly)), prefix + " " + card.Name + " card weekly");
                failures += Expect(card.MonthlyText == Ref.Format(Ref.Monthly(yearly)), prefix + " " + card.Name + " card monthly");
                failures += Expect(card.YearlyText == Ref.Format(yearly), prefix + " " + card.Name + " card yearly");
                failures += Expect(card.ShareText == Ref.Share(yearly, expected.CategoryYearly[SampleBudget.LivingExpensesId]).ToString("0.0", UsCulture) + "%", prefix + " " + card.Name + " card share");
            }
        }
        else
        {
            failures += Expect(dashboard.LivingSubcategories.Count == 0, prefix + " hides living subcategory cards when groups are off");
        }

        return failures;
    }

    private static int ExpectCategoryPages(MainWindowViewModel vm, Expected expected, string prefix)
    {
        var failures = 0;
        string[] ids =
        [
            SampleBudget.IncomeId,
            SampleBudget.LivingExpensesId,
            SampleBudget.DebtId,
            SampleBudget.SavingsId,
            SampleBudget.CharityId,
            SampleBudget.EntertainmentId
        ];

        for (var i = 0; i < ids.Length; i++)
        {
            vm.ShowPage(ids[i]);
            var page = RequirePage(vm);
            var yearly = expected.CategoryYearly[ids[i]];
            failures += Expect(page.SubtotalWeeklyText == Ref.Format(Ref.Weekly(yearly)), prefix + " " + ids[i] + " weekly subtotal");
            failures += Expect(page.SubtotalFortnightlyText == Ref.Format(Ref.Fortnightly(yearly)), prefix + " " + ids[i] + " fortnightly subtotal");
            failures += Expect(page.SubtotalMonthlyText == Ref.Format(Ref.Monthly(yearly)), prefix + " " + ids[i] + " monthly subtotal");
            failures += Expect(page.SubtotalYearlyText == Ref.Format(yearly), prefix + " " + ids[i] + " yearly subtotal");

            if (page.SubcategoriesEnabled)
            {
                for (var s = 0; s < page.VisibleSections.Count; s++)
                {
                    var section = page.VisibleSections[s];
                    var sectionYearly = string.Equals(section.Id, BudgetCategory.UncategorizedId, StringComparison.Ordinal)
                        ? expected.UnassignedYearly[ids[i]]
                        : expected.SubcategoryYearly[section.Id];
                    failures += Expect(section.WeeklyText == Ref.Format(Ref.Weekly(sectionYearly)), prefix + " " + section.Name + " section weekly");
                    failures += Expect(section.FortnightlyText == Ref.Format(Ref.Fortnightly(sectionYearly)), prefix + " " + section.Name + " section fortnightly");
                    failures += Expect(section.MonthlyText == Ref.Format(Ref.Monthly(sectionYearly)), prefix + " " + section.Name + " section monthly");
                    failures += Expect(section.YearlyText == Ref.Format(sectionYearly), prefix + " " + section.Name + " section yearly");
                    failures += ExpectLines(section.Lines, expected, prefix + " " + section.Name);
                }
            }
            else
            {
                failures += ExpectLines(page.VisibleLines, expected, prefix + " " + ids[i]);
            }
        }

        vm.ShowPage(MainWindowViewModel.DashboardPageId);
        return failures;
    }

    private static int ExpectLines(IEnumerable<BudgetLineViewModel> lines, Expected expected, string prefix)
    {
        var failures = 0;
        foreach (var line in lines)
        {
            var yearly = expected.ItemYearly[line.Id];
            failures += Expect(line.WeeklyText == Ref.Format(Ref.Weekly(yearly)), prefix + " " + line.Name + " weekly");
            failures += Expect(line.FortnightlyText == Ref.Format(Ref.Fortnightly(yearly)), prefix + " " + line.Name + " fortnightly");
            failures += Expect(line.MonthlyText == Ref.Format(Ref.Monthly(yearly)), prefix + " " + line.Name + " monthly");
            failures += Expect(line.YearlyText == Ref.Format(yearly), prefix + " " + line.Name + " yearly");
        }

        return failures;
    }

    private static int ExpectEditorPreview(MainWindowViewModel vm, string prefix)
    {
        var failures = 0;
        vm.ShowPage(SampleBudget.SavingsId);
        var page = RequirePage(vm);
        page.BeginAdd();
        page.Editor.AmountText = "10.01";
        page.Editor.SelectPeriodCommand.Execute("Fortnightly");
        var yearly = Ref.Yearly(10.01m, BudgetPeriod.Fortnightly);
        failures += Expect(page.Editor.PreviewWeekly == Ref.Format(Ref.Weekly(yearly)), prefix + " weekly");
        failures += Expect(page.Editor.PreviewFortnightly == Ref.Format(Ref.Fortnightly(yearly)), prefix + " fortnightly");
        failures += Expect(page.Editor.PreviewMonthly == Ref.Format(Ref.Monthly(yearly)), prefix + " monthly");
        failures += Expect(page.Editor.PreviewYearly == Ref.Format(yearly), prefix + " yearly");
        page.Editor.CancelCommand.Execute(null);
        vm.ShowPage(MainWindowViewModel.DashboardPageId);
        return failures;
    }

    private static int ExpectHistorySingleYear(MainWindowViewModel vm, string prefix)
    {
        vm.ShowPage(MainWindowViewModel.HistoryPageId);
        var failures = Expect(!vm.HistoryPage.HasMultipleYears, prefix + " stays empty with one year");
        failures += Expect(vm.HistoryPage.TableRows.Count == 0, prefix + " has no money rows with one year");
        vm.ShowPage(MainWindowViewModel.DashboardPageId);
        return failures;
    }

    private static int ExpectHistoryRow(
        HistoryViewModel history,
        string name,
        decimal year2026,
        decimal year2027,
        decimal year2028,
        string prefix)
    {
        var failures = 0;
        var row = FindHistoryRow(history, name);
        failures += Expect(row is not null, prefix + " row exists");
        if (row is null)
        {
            return failures;
        }

        failures += Expect(row.YearAmounts.Count == 3, prefix + " lists three years");
        if (row.YearAmounts.Count == 3)
        {
            failures += Expect(row.YearAmounts[0].AmountText == Ref.Format(year2026), prefix + " 2026 amount");
            failures += Expect(row.YearAmounts[1].AmountText == Ref.Format(year2027), prefix + " 2027 amount");
            failures += Expect(row.YearAmounts[2].AmountText == Ref.Format(year2028), prefix + " 2028 amount");
        }

        failures += Expect(row.YearOverYear.Count == 2, prefix + " has two year-over-year changes");
        if (row.YearOverYear.Count == 2)
        {
            failures += Expect(row.YearOverYear[0].DollarText == Ref.FormatDelta(year2027 - year2026), prefix + " 2026-2027 dollar change");
            failures += Expect(row.YearOverYear[0].PercentText == Ref.FormatPercentChange(year2026, year2027), prefix + " 2026-2027 percent change");
            failures += Expect(row.YearOverYear[1].DollarText == Ref.FormatDelta(year2028 - year2027), prefix + " 2027-2028 dollar change");
            failures += Expect(row.YearOverYear[1].PercentText == Ref.FormatPercentChange(year2027, year2028), prefix + " 2027-2028 percent change");
        }

        failures += Expect(row.SpanDollarText == Ref.FormatDelta(year2028 - year2026), prefix + " span dollar change");
        failures += Expect(row.SpanPercentText == Ref.FormatPercentChange(year2026, year2028), prefix + " span percent change");
        return failures;
    }

    private static int ExpectMetric(SummaryMetricViewModel metric, decimal yearly, string prefix)
    {
        var failures = 0;
        failures += Expect(metric.WeeklyText == Ref.Format(Ref.Weekly(yearly)), prefix + " weekly");
        failures += Expect(metric.FortnightlyText == Ref.Format(Ref.Fortnightly(yearly)), prefix + " fortnightly");
        failures += Expect(metric.MonthlyText == Ref.Format(Ref.Monthly(yearly)), prefix + " monthly");
        failures += Expect(metric.YearlyText == Ref.Format(yearly), prefix + " yearly");
        return failures;
    }

    private static int ExpectRow(PeriodTotalsRowViewModel row, decimal yearly, string prefix)
    {
        var failures = 0;
        failures += Expect(row.WeeklyText == Ref.Format(Ref.Weekly(yearly)), prefix + " weekly");
        failures += Expect(row.FortnightlyText == Ref.Format(Ref.Fortnightly(yearly)), prefix + " fortnightly");
        failures += Expect(row.MonthlyText == Ref.Format(Ref.Monthly(yearly)), prefix + " monthly");
        failures += Expect(row.YearlyText == Ref.Format(yearly), prefix + " yearly");
        return failures;
    }

    private static MainWindowViewModel CreateViewModel(string tempDir, string name, BudgetArchive archive)
    {
        var path = Path.Combine(tempDir, name + ".json");
        var store = new BudgetStore(path);
        store.Save(archive);
        return new MainWindowViewModel(store.LoadOrSeed(), store, checkForUpdatesOnStartup: false);
    }

    private static BudgetArchive CreateArchive()
        => BudgetArchive.FromSingleYear(CreateFixture(), 2026);

    private static BudgetSnapshot CreateFixture()
    {
        var income = Category(SampleBudget.IncomeId, "Income", true, true,
        [
            Sub("wages", "Wages",
            [
                Item("weekly-wage", "Weekly wage", 100.01m, BudgetPeriod.Weekly),
                Item("fortnightly-wage", "Fortnightly wage", 200.03m, BudgetPeriod.Fortnightly)
            ])
        ]);
        income.AddItem(Item("monthly-bonus", "Monthly bonus", 50.07m, BudgetPeriod.Monthly), subcategoryId: null);
        income.AddItem(Item("yearly-other", "Yearly other", 600.11m, BudgetPeriod.Yearly), subcategoryId: null);

        var living = Category(SampleBudget.LivingExpensesId, "Living Expenses", false, true,
        [
            Sub("house", "House",
            [
                Item("rent", "Rent", 250.13m, BudgetPeriod.Monthly),
                Item("groceries", "Groceries", 12.34m, BudgetPeriod.Weekly)
            ]),
            Sub("insurance", "Insurance",
            [
                Item("insurance", "Insurance", 1335.44m, BudgetPeriod.Yearly)
            ])
        ]);
        living.AddItem(Item("misc", "Misc", 7.77m, BudgetPeriod.Fortnightly), subcategoryId: null);

        var debt = Category(SampleBudget.DebtId, "Debt", false, false, []);
        debt.AddItem(Item("weekly-debt", "Weekly debt", 10.10m, BudgetPeriod.Weekly), subcategoryId: null);
        debt.AddItem(Item("yearly-debt", "Yearly debt", 99.99m, BudgetPeriod.Yearly), subcategoryId: null);

        var savings = Category(SampleBudget.SavingsId, "Savings", false, true,
        [
            Sub("emergency", "Emergency",
            [
                Item("emergency", "Emergency fund", 25.25m, BudgetPeriod.Monthly)
            ])
        ]);
        savings.AddItem(Item("loose-save", "Loose save", 1.01m, BudgetPeriod.Weekly), subcategoryId: null);

        var charity = Category(SampleBudget.CharityId, "Charity", false, false, []);
        charity.AddItem(Item("gift", "Gift", 12.34m, BudgetPeriod.Yearly), subcategoryId: null);

        var entertainment = Category(SampleBudget.EntertainmentId, "Entertainment", false, true,
        [
            Sub("fun", "Fun",
            [
                Item("games", "Games", 3.33m, BudgetPeriod.Fortnightly)
            ])
        ]);
        entertainment.AddItem(Item("outing", "Outing", 4.44m, BudgetPeriod.Monthly), subcategoryId: null);

        var snapshot = new BudgetSnapshot("Maths fixture", income, [living, debt, savings, charity, entertainment]);
        snapshot.Recalculate();
        return snapshot;
    }

    private static BudgetSnapshot CreateEmptySnapshot()
    {
        var income = Category(SampleBudget.IncomeId, "Income", true, false, []);
        var living = Category(SampleBudget.LivingExpensesId, "Living Expenses", false, true, []);
        var debt = Category(SampleBudget.DebtId, "Debt", false, false, []);
        var savings = Category(SampleBudget.SavingsId, "Savings", false, false, []);
        var charity = Category(SampleBudget.CharityId, "Charity", false, false, []);
        var entertainment = Category(SampleBudget.EntertainmentId, "Entertainment", false, false, []);
        return new BudgetSnapshot("Empty", income, [living, debt, savings, charity, entertainment]);
    }

    private static BudgetCategory Category(
        string id,
        string name,
        bool isIncome,
        bool subcategoriesEnabled,
        IReadOnlyList<BudgetSubcategory> subcategories)
        => new(id, name, "#1C2830", "#1C2830", "#F7F3EB", isIncome, [], subcategories, subcategoriesEnabled);

    private static BudgetSubcategory Sub(string id, string name, IReadOnlyList<BudgetItem> items)
        => new(id, name, "#EFEAE0", "#5C6B73", items);

    private static BudgetItem Item(string id, string name, decimal amount, BudgetPeriod period)
        => new(id, name, Ref.Yearly(amount, period), amount, period);

    private static CategoryDetailViewModel RequirePage(MainWindowViewModel vm)
        => vm.CategoryPage ?? throw new InvalidOperationException("Category page missing.");

    private static void SelectSubcategory(ItemEditorViewModel editor, string subcategoryId)
    {
        for (var i = 0; i < editor.Subcategories.Count; i++)
        {
            if (string.Equals(editor.Subcategories[i].Id, subcategoryId, StringComparison.Ordinal))
            {
                editor.SelectedSubcategory = editor.Subcategories[i];
                return;
            }
        }

        throw new InvalidOperationException("Subcategory option missing: " + subcategoryId);
    }

    private static BudgetItem? FindItem(BudgetSnapshot snapshot, string categoryId, string name)
    {
        var category = snapshot.FindCategory(categoryId);
        if (category is null)
        {
            return null;
        }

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

    private static BudgetItem? FindItemById(BudgetSnapshot snapshot, string itemId)
    {
        var income = snapshot.Income.FindItem(itemId, out _);
        if (income is not null)
        {
            return income;
        }

        for (var i = 0; i < snapshot.OutgoingCategories.Count; i++)
        {
            var found = snapshot.OutgoingCategories[i].FindItem(itemId, out _);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static BudgetSubcategory? FindSubcategory(BudgetSnapshot snapshot, string subcategoryId)
    {
        var income = snapshot.Income.FindSubcategory(subcategoryId);
        if (income is not null)
        {
            return income;
        }

        for (var i = 0; i < snapshot.OutgoingCategories.Count; i++)
        {
            var found = snapshot.OutgoingCategories[i].FindSubcategory(subcategoryId);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static BudgetLineViewModel? FindVisibleLine(CategoryDetailViewModel page, string name)
    {
        for (var i = 0; i < page.VisibleLines.Count; i++)
        {
            if (string.Equals(page.VisibleLines[i].Name, name, StringComparison.Ordinal))
            {
                return page.VisibleLines[i];
            }
        }

        for (var s = 0; s < page.VisibleSections.Count; s++)
        {
            var lines = page.VisibleSections[s].Lines;
            for (var i = 0; i < lines.Count; i++)
            {
                if (string.Equals(lines[i].Name, name, StringComparison.Ordinal))
                {
                    return lines[i];
                }
            }
        }

        return null;
    }

    private static HistoryTableRowViewModel? FindHistoryRow(HistoryViewModel history, string name)
    {
        for (var i = 0; i < history.TableRows.Count; i++)
        {
            if (string.Equals(history.TableRows[i].Name, name, StringComparison.Ordinal))
            {
                return history.TableRows[i];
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

    private sealed class Expected
    {
        public decimal IncomeYearly { get; set; }
        public decimal OutgoingYearly { get; set; }
        public decimal RemainingYearly { get; set; }
        public Dictionary<string, decimal> ItemYearly { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, decimal> CategoryYearly { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, decimal> SubcategoryYearly { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, decimal> UnassignedYearly { get; } = new(StringComparer.Ordinal);

        public static Expected FromSnapshot(BudgetSnapshot snapshot)
        {
            var expected = new Expected();
            expected.IncomeYearly = AddCategory(expected, snapshot.Income);
            decimal outgoing = 0m;
            for (var i = 0; i < snapshot.OutgoingCategories.Count; i++)
            {
                outgoing += AddCategory(expected, snapshot.OutgoingCategories[i]);
            }

            expected.OutgoingYearly = outgoing;
            expected.RemainingYearly = expected.IncomeYearly - expected.OutgoingYearly;
            return expected;
        }

        private static decimal AddCategory(Expected expected, BudgetCategory category)
        {
            decimal unassigned = 0m;
            for (var i = 0; i < category.Items.Count; i++)
            {
                var yearly = Ref.Yearly(category.Items[i].InputAmount, category.Items[i].InputPeriod);
                expected.ItemYearly[category.Items[i].Id] = yearly;
                unassigned += yearly;
            }

            expected.UnassignedYearly[category.Id] = unassigned;
            decimal total = unassigned;
            for (var s = 0; s < category.Subcategories.Count; s++)
            {
                var subcategory = category.Subcategories[s];
                decimal subtotal = 0m;
                for (var i = 0; i < subcategory.Items.Count; i++)
                {
                    var yearly = Ref.Yearly(subcategory.Items[i].InputAmount, subcategory.Items[i].InputPeriod);
                    expected.ItemYearly[subcategory.Items[i].Id] = yearly;
                    subtotal += yearly;
                }

                expected.SubcategoryYearly[subcategory.Id] = subtotal;
                total += subtotal;
            }

            expected.CategoryYearly[category.Id] = total;
            return total;
        }
    }

    private static class Ref
    {
        public static decimal Yearly(decimal amount, BudgetPeriod period) => period switch
        {
            BudgetPeriod.Weekly => amount * 52m,
            BudgetPeriod.Fortnightly => amount * 26m,
            BudgetPeriod.Monthly => amount * 12m,
            _ => amount
        };

        public static decimal Weekly(decimal yearly) => yearly / 52m;

        public static decimal Fortnightly(decimal yearly) => yearly / 26m;

        public static decimal Monthly(decimal yearly) => yearly / 12m;

        public static decimal ForPeriod(decimal yearly, BudgetPeriod period) => period switch
        {
            BudgetPeriod.Weekly => Weekly(yearly),
            BudgetPeriod.Fortnightly => Fortnightly(yearly),
            BudgetPeriod.Monthly => Monthly(yearly),
            _ => yearly
        };

        public static decimal Share(decimal part, decimal whole)
            => whole <= 0m ? 0m : decimal.Round(part / whole * 100m, 1, MidpointRounding.ToEven);

        public static string Format(decimal amount)
        {
            var rounded = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
            var sign = rounded < 0m ? "-" : string.Empty;
            return sign + "$" + Math.Abs(rounded).ToString("#,##0.00", UsCulture);
        }

        public static string FormatDelta(decimal delta)
        {
            if (delta > 0m)
            {
                return "+" + Format(delta);
            }

            if (delta < 0m)
            {
                return "-" + Format(Math.Abs(delta));
            }

            return Format(0m);
        }

        public static string FormatPercent(decimal percent)
        {
            var formatted = Math.Abs(percent).ToString("0.0", CultureInfo.InvariantCulture) + "%";
            if (percent > 0m)
            {
                return "+" + formatted;
            }

            if (percent < 0m)
            {
                return "-" + formatted;
            }

            return formatted;
        }

        public static string FormatPercentChange(decimal fromAmount, decimal toAmount)
        {
            if (fromAmount == 0m)
            {
                return toAmount == 0m ? "0.0%" : "n/a";
            }

            return FormatPercent((toAmount - fromAmount) / fromAmount * 100m);
        }

        public static string SummaryNote(decimal weeklyRemaining, decimal yearlyRemaining)
        {
            var yearlyRounded = decimal.Round(yearlyRemaining, 2, MidpointRounding.AwayFromZero);
            if (yearlyRounded > 0m)
            {
                return "Weekly surplus " + Format(weeklyRemaining)
                    + " · yearly surplus " + Format(yearlyRemaining)
                    + ". Income covers outgoing with a small buffer.";
            }

            if (yearlyRounded < 0m)
            {
                return "Weekly shortfall " + Format(Math.Abs(weeklyRemaining))
                    + " · yearly shortfall " + Format(Math.Abs(yearlyRemaining))
                    + ". Outgoing is higher than income.";
            }

            return "Income exactly covers outgoing.";
        }
    }
}
