using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Data;

internal static class BulkAssignVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-bulk-assign-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            failures += VerifyToolbarAvailability();
            failures += VerifyFilterKeepsSelection(tempDir);
            failures += VerifyAssignSavesActiveYearOnly(tempDir);
            failures += VerifyCancelLeavesBudgetUnchanged(tempDir);
            failures += VerifyHintPreferencePersists(tempDir);
            failures += VerifyAssignMenuLightDismiss();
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
            Console.WriteLine("Bulk assign verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " bulk assign verification check(s) failed.");
        return 1;
    }

    private static int VerifyToolbarAvailability()
    {
        var failures = 0;
        var snapshot = SampleBudget.CreateBulkAssignPreview();
        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        var income = snapshot.FindCategory(SampleBudget.IncomeId)
            ?? throw new InvalidOperationException("Income missing.");

        var livingPage = new CategoryDetailViewModel(living, () => { }, () => { });
        failures += Expect(livingPage.CanBulkSelect, "living expenses shows bulk assign");
        failures += Expect(livingPage.CanUseBulkAssign, "bulk assign is enabled on living expenses");
        failures += Expect(livingPage.CanToggleSubcategories, "subcategories toggle starts enabled");
        failures += Expect(livingPage.IsManageSubcategoriesEnabled, "manage subcategories starts enabled");
        failures += Expect(livingPage.CanAddItem, "add item starts enabled");

        livingPage.BeginAdd();
        failures += Expect(livingPage.CanUseBulkAssign, "bulk assign stays available while add-item panel is open");
        livingPage.Editor.CancelCommand.Execute(null);

        livingPage.BeginManageSubcategories();
        livingPage.Manager.ShowAddForm();
        failures += Expect(livingPage.CanUseBulkAssign, "bulk assign stays available while manage add form is open");
        livingPage.Manager.CancelAddCommand.Execute(null);
        livingPage.Manager.CloseCommand.Execute(null);

        livingPage.EnterSelectMode();
        failures += Expect(livingPage.IsSelectMode, "bulk assign mode opens");
        failures += Expect(livingPage.IsBulkAssignHintVisible, "bulk assign hint shows when entering the mode");
        livingPage.DismissBulkAssignHint();
        failures += Expect(!livingPage.IsBulkAssignHintVisible, "bulk assign hint can be dismissed");
        livingPage.EnterSelectMode();
        failures += Expect(!livingPage.IsBulkAssignHintVisible, "bulk assign hint does not reappear while already in the mode");
        failures += Expect(!livingPage.CanToggleSubcategories, "subcategories toggle disables in bulk assign mode");
        failures += Expect(!livingPage.IsManageSubcategoriesEnabled, "manage subcategories disables in bulk assign mode");
        failures += Expect(!livingPage.CanAddItem, "add item disables in bulk assign mode");
        failures += Expect(livingPage.ToggleSubcategoriesCommand.CanExecute(null) == false, "subcategories command cannot execute in bulk assign mode");
        failures += Expect(livingPage.ManageSubcategoriesCommand.CanExecute(null) == false, "manage command cannot execute in bulk assign mode");
        failures += Expect(livingPage.AddItemCommand.CanExecute(null) == false, "add command cannot execute in bulk assign mode");

        livingPage.SearchText = "Amazon";
        failures += Expect(livingPage.SearchText == "Amazon", "filter stays usable in bulk assign mode");

        livingPage.ExitSelectMode();
        livingPage.EnterSelectMode();
        failures += Expect(livingPage.IsBulkAssignHintVisible, "bulk assign hint shows again on a later entry");
        failures += Expect(livingPage.HandleEscape(), "escape dismisses the bulk assign hint first");
        failures += Expect(!livingPage.IsBulkAssignHintVisible, "escape hides the bulk assign hint");
        failures += Expect(livingPage.IsSelectMode, "escape leaves bulk assign mode open after dismissing the hint");
        livingPage.HandleEscape();
        failures += Expect(!livingPage.IsSelectMode, "escape exits bulk assign mode");
        failures += Expect(livingPage.CanToggleSubcategories, "subcategories toggle re-enables after escape");
        failures += Expect(livingPage.IsManageSubcategoriesEnabled, "manage subcategories re-enables after escape");
        failures += Expect(livingPage.CanAddItem, "add item re-enables after escape");

        var incomePage = new CategoryDetailViewModel(income, () => { }, () => { });
        failures += Expect(!incomePage.CanBulkSelect, "income with subcategories off hides bulk assign");
        failures += Expect(!incomePage.CanUseBulkAssign, "income with subcategories off cannot enter bulk assign");
        incomePage.EnterSelectMode();
        failures += Expect(!incomePage.IsSelectMode, "enter bulk assign is ignored when subcategories are off");

        income.SetSubcategoriesEnabled(true);
        income.AddSubcategory("Wages", "#D9EAD3", "#5B8A4A");
        incomePage.Refresh();
        failures += Expect(incomePage.CanBulkSelect, "income shows bulk assign after subcategories are turned on");
        failures += Expect(incomePage.CanUseBulkAssign, "income can enter bulk assign after subcategories are turned on");

        return failures;
    }

    private static int VerifyFilterKeepsSelection(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "filter-selection.json");
        var store = new BudgetStore(path);
        var snapshot = SampleBudget.CreateBulkAssignPreview();
        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        var page = new CategoryDetailViewModel(living, () => { }, () => store.Save(BudgetArchive.FromSingleYear(snapshot, 2026)));

        page.EnterSelectMode();
        var amazon = FindVisibleItem(page, "Amazon Marketplace")
            ?? throw new InvalidOperationException("Amazon Marketplace missing.");
        var chemist = FindVisibleItem(page, "Chemist Warehouse")
            ?? throw new InvalidOperationException("Chemist Warehouse missing.");
        page.SetItemSelected(amazon.Id, selected: true);
        page.SetItemSelected(chemist.Id, selected: true);
        failures += Expect(page.SelectedCount == 2, "two uncategorised items start selected");

        page.SearchText = "Netflix";
        failures += Expect(FindVisibleItem(page, "Amazon Marketplace") is null, "filter hides previously ticked amazon");
        failures += Expect(page.SelectedCount == 2, "filter keeps hidden ticks in the selected count");
        var netflix = FindVisibleItem(page, "Netflix")
            ?? throw new InvalidOperationException("Netflix missing after filter.");
        page.SetItemSelected(netflix.Id, selected: true);
        failures += Expect(page.SelectedCount == 3, "ticking a filtered item adds to the full selection");

        page.SearchText = string.Empty;
        var restoredAmazon = FindVisibleItem(page, "Amazon Marketplace");
        var restoredChemists = FindVisibleItem(page, "Chemist Warehouse");
        var restoredNetflix = FindVisibleItem(page, "Netflix");
        failures += Expect(restoredAmazon is not null && restoredAmazon.IsSelected, "clearing the filter restores amazon tick");
        failures += Expect(restoredChemists is not null && restoredChemists.IsSelected, "clearing the filter restores chemist tick");
        failures += Expect(restoredNetflix is not null && restoredNetflix.IsSelected, "clearing the filter restores netflix tick");

        page.SearchText = "Amazon";
        var uncategorized = page.FindVisibleSection(BudgetCategory.UncategorizedId)
            ?? throw new InvalidOperationException("Uncategorized section missing.");
        failures += Expect(uncategorized.Lines.Count == 1, "amazon filter shows one uncategorised row");
        page.ToggleSectionSelectCommand.Execute(BudgetCategory.UncategorizedId);
        failures += Expect(page.SelectedCount == 2, "group select-all only affects currently visible rows");
        page.SearchText = string.Empty;
        failures += Expect(FindVisibleItem(page, "Amazon Marketplace")?.IsSelected == false, "select-all untick only cleared the visible amazon row");
        failures += Expect(FindVisibleItem(page, "Chemist Warehouse")?.IsSelected == true, "hidden chemist tick survives group untick of visible rows");
        failures += Expect(FindVisibleItem(page, "Netflix")?.IsSelected == true, "hidden netflix tick survives group untick of visible rows");

        return failures;
    }

    private static int VerifyAssignSavesActiveYearOnly(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "assign-save.json");
        var year2026 = SampleBudget.CreateBulkAssignPreview();
        var year2027 = SampleBudget.CreateBulkAssignPreview();
        year2027.IsSampleData = false;
        var archive = new BudgetArchive(
            2026,
            new Dictionary<int, BudgetSnapshot>
            {
                [2026] = year2026,
                [2027] = year2027
            });
        var store = new BudgetStore(path);
        store.Save(archive);

        var vm = new MainWindowViewModel(archive, store, checkForUpdatesOnStartup: false);
        vm.ShowPage(SampleBudget.LivingExpensesId);
        var page = vm.CategoryPage ?? throw new InvalidOperationException("Living Expenses page missing.");
        page.EnterSelectMode();

        var amazon = FindVisibleItem(page, "Amazon Marketplace")
            ?? throw new InvalidOperationException("Amazon Marketplace missing.");
        var chemist = FindVisibleItem(page, "Chemist Warehouse")
            ?? throw new InvalidOperationException("Chemist Warehouse missing.");
        page.SetItemSelected(amazon.Id, selected: true);
        page.SetItemSelected(chemist.Id, selected: true);
        page.AssignSelectedCommand.Execute("food");

        failures += Expect(!page.IsSelectMode, "assign exits bulk assign mode");
        var living2026 = archive.ActiveSnapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("2026 living expenses missing.");
        living2026.FindItem(amazon.Id, out var amazonSub);
        living2026.FindItem(chemist.Id, out var chemistSub);
        failures += Expect(amazonSub is not null && amazonSub.Id == "food", "amazon moves to food");
        failures += Expect(chemistSub is not null && chemistSub.Id == "food", "chemist moves to food");
        failures += Expect(living2026.FindSubcategory("food")?.ItemCount == 4, "food gains the two assigned items");
        failures += Expect(living2026.Items.Count == 25, "uncategorised count drops after assign");

        var reloaded = new BudgetStore(path).LoadOrSeed();
        var reloaded2026 = reloaded.ActiveSnapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Reloaded 2026 living expenses missing.");
        reloaded2026.FindItem(amazon.Id, out var reloadedAmazonSub);
        failures += Expect(reloaded.ActiveYear == 2026, "reload keeps active year 2026");
        failures += Expect(reloadedAmazonSub is not null && reloadedAmazonSub.Id == "food", "budget.json stores the bulk assignment");

        var living2027 = reloaded.GetYear(2027)?.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("2027 living expenses missing.");
        failures += Expect(FindItemByName(living2027, "Amazon Marketplace")?.SubcategoryId is null, "inactive year keeps amazon uncategorised");
        failures += Expect(living2027.Items.Count == 27, "inactive year keeps the original uncategorised count");

        return failures;
    }

    private static int VerifyCancelLeavesBudgetUnchanged(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "cancel.json");
        var snapshot = SampleBudget.CreateBulkAssignPreview();
        var archive = BudgetArchive.FromSingleYear(snapshot, 2026);
        var store = new BudgetStore(path);
        store.Save(archive);

        var vm = new MainWindowViewModel(archive, store, checkForUpdatesOnStartup: false);
        vm.ShowPage(SampleBudget.LivingExpensesId);
        var page = vm.CategoryPage ?? throw new InvalidOperationException("Living Expenses page missing.");
        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        var beforeCount = living.Items.Count;
        var amazon = FindVisibleItem(page, "Amazon Marketplace")
            ?? throw new InvalidOperationException("Amazon Marketplace missing.");

        page.EnterSelectMode();
        page.SetItemSelected(amazon.Id, selected: true);
        page.CancelSelectCommand.Execute(null);
        failures += Expect(!page.IsSelectMode, "cancel exits bulk assign mode");
        failures += Expect(living.Items.Count == beforeCount, "cancel leaves uncategorised items in place");
        living.FindItem(amazon.Id, out var amazonSub);
        failures += Expect(amazonSub is null, "cancel does not assign amazon");

        page.EnterSelectMode();
        page.SetItemSelected(amazon.Id, selected: true);
        page.DismissBulkAssignHint();
        page.HandleEscape();
        failures += Expect(!page.IsSelectMode, "escape exits bulk assign mode");
        living.FindItem(amazon.Id, out amazonSub);
        failures += Expect(amazonSub is null, "escape does not assign amazon");

        var reloaded = new BudgetStore(path).LoadOrSeed().ActiveSnapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Reloaded living expenses missing.");
        failures += Expect(FindItemByName(reloaded, "Amazon Marketplace")?.SubcategoryId is null, "cancel and escape leave amazon uncategorised in budget.json");
        failures += Expect(reloaded.Items.Count == beforeCount, "cancel and escape keep the uncategorised count in budget.json");

        return failures;
    }

    private static int VerifyHintPreferencePersists(string tempDir)
    {
        var failures = 0;
        var path = Path.Combine(tempDir, "hint-preference.json");
        var settingsPath = Path.Combine(tempDir, AppSettingsStore.FileName);
        var backupPath = Path.Combine(tempDir, "hint-preference-backup.json");
        var snapshot = SampleBudget.CreateBulkAssignPreview();
        var archive = BudgetArchive.FromSingleYear(snapshot, 2026);
        var store = new BudgetStore(path);
        store.Save(archive);

        var vm = new MainWindowViewModel(archive, store, checkForUpdatesOnStartup: false);
        vm.ShowPage(SampleBudget.LivingExpensesId);
        var page = vm.CategoryPage ?? throw new InvalidOperationException("Living Expenses page missing.");
        page.EnterSelectMode();
        failures += Expect(page.IsBulkAssignHintVisible, "bulk assign hint shows by default");
        failures += Expect(vm.IsBulkAssignHintVisible, "window reports the bulk assign hint is visible");

        vm.DontShowBulkAssignHintAgainCommand.Execute(null);
        failures += Expect(!page.IsBulkAssignHintVisible, "don't show again hides the bulk assign hint immediately");
        failures += Expect(page.IsSelectMode, "don't show again leaves bulk assign mode open");
        failures += Expect(File.Exists(settingsPath), "don't show again writes settings.json");
        failures += Expect(
            File.ReadAllText(settingsPath).Contains("\"hideBulkAssignHint\": true", StringComparison.Ordinal),
            "settings.json stores hideBulkAssignHint");
        failures += Expect(
            !File.ReadAllText(path).Contains("hideBulkAssignHint", StringComparison.Ordinal),
            "budget.json does not store the bulk assign hint preference");

        page.ExitSelectMode();
        page.EnterSelectMode();
        failures += Expect(page.IsSelectMode, "bulk assign reopens after don't show again");
        failures += Expect(!page.IsBulkAssignHintVisible, "bulk assign hint stays hidden on the next entry");

        var reloadedStore = new BudgetStore(path);
        var reloadedArchive = reloadedStore.LoadOrSeed();
        var reloadedVm = new MainWindowViewModel(reloadedArchive, reloadedStore, checkForUpdatesOnStartup: false);
        reloadedVm.ShowPage(SampleBudget.LivingExpensesId);
        var reloadedPage = reloadedVm.CategoryPage ?? throw new InvalidOperationException("Reloaded living expenses page missing.");
        reloadedPage.EnterSelectMode();
        failures += Expect(!reloadedPage.IsBulkAssignHintVisible, "bulk assign hint stays hidden after reload");

        BudgetBackup.WriteFile(backupPath, reloadedArchive);
        var backupJson = File.ReadAllText(backupPath);
        failures += Expect(!backupJson.Contains("hideBulkAssignHint", StringComparison.Ordinal), "backup JSON omits the bulk assign hint preference");

        reloadedArchive.ActiveSnapshot.ClearAllItems();
        reloadedStore.Save(reloadedArchive);
        failures += Expect(reloadedVm.TryPrepareBackupRestore(backupPath, out var restoreError), "hint preference restore accepts the backup");
        failures += Expect(string.IsNullOrEmpty(restoreError), "hint preference restore reports no error");
        reloadedVm.ConfirmLoadBackupCommand.Execute(null);
        reloadedVm.ShowPage(SampleBudget.LivingExpensesId);
        var restoredPage = reloadedVm.CategoryPage ?? throw new InvalidOperationException("Restored living expenses page missing.");
        restoredPage.EnterSelectMode();
        failures += Expect(!restoredPage.IsBulkAssignHintVisible, "loading a backup does not reset the hidden bulk assign hint");
        failures += Expect(
            File.ReadAllText(settingsPath).Contains("\"hideBulkAssignHint\": true", StringComparison.Ordinal),
            "loading a backup leaves settings.json unchanged");

        return failures;
    }

    private static int VerifyAssignMenuLightDismiss()
    {
        var failures = 0;
        EnsureHeadlessApp();

        var window = App.CreateMainWindow(
            "living-expenses",
            checkForUpdatesOnStartup: false,
            bulkAssignPreview: true);
        window.Width = 1440;
        window.Height = 980;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();
        Pump();

        try
        {
            var vm = window.DataContext as MainWindowViewModel
                ?? throw new InvalidOperationException("Bulk assign window view model missing.");
            var page = vm.CategoryPage ?? throw new InvalidOperationException("Living Expenses page missing.");
            page.EnterSelectMode();
            page.DismissBulkAssignHint();
            Pump();
            Thread.Sleep(280);
            Pump();
            Pump();

            var amazon = FindVisibleItem(page, "Amazon Marketplace")
                ?? throw new InvalidOperationException("Amazon Marketplace missing.");
            page.SetItemSelected(amazon.Id, selected: true);
            page.OpenAssignMenu();
            Pump();
            Pump();
            failures += Expect(page.IsAssignMenuOpen, "assign menu opens before light-dismiss");

            var menu = FindAssignMenu(window)
                ?? throw new InvalidOperationException("Assign menu missing from the visual tree.");
            var emptyPoint = FindEmptyDismissPoint(window, menu);
            Click(window, emptyPoint);
            failures += Expect(!page.IsAssignMenuOpen, "clicking an empty area closes the assign menu");
            failures += Expect(page.IsSelectMode, "light-dismiss leaves bulk assign mode open");
            failures += Expect(page.SelectedCount == 1, "empty-area light-dismiss does not change the selection");
            failures += Expect(
                FindVisibleItem(page, "Amazon Marketplace") is not null
                    && page.FindVisibleSection(BudgetCategory.UncategorizedId)?.Lines.Any(line => line.Id == amazon.Id) == true,
                "empty-area light-dismiss does not assign the selected item");

            page.OpenAssignMenu();
            Pump();
            Pump();
            failures += Expect(page.IsAssignMenuOpen, "assign menu reopens after light-dismiss");
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Pump();
            failures += Expect(!page.IsAssignMenuOpen, "escape still closes the assign menu");
            failures += Expect(page.IsSelectMode, "escape leaves bulk assign mode open after closing the menu");

            page.OpenAssignMenu();
            Pump();
            Pump();
            var option = FindAssignOption(window, "Food")
                ?? throw new InvalidOperationException("Food assign option missing.");
            Click(window, CenterOf(option, window));
            failures += Expect(!page.IsSelectMode, "clicking an assign option still assigns and exits bulk assign");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static bool _headlessReady;

    private static void EnsureHeadlessApp()
    {
        if (_headlessReady)
        {
            return;
        }

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            })
            .WithInterFont()
            .SetupWithoutStarting();
        _headlessReady = true;
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(MainWindow window, Point point)
    {
        window.MouseMove(point, RawInputModifiers.None);
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
        Pump();
        Pump();
    }

    private static Border? FindAssignMenu(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Border border && border.Classes.Contains("assign-menu") && border.IsVisible && border.Bounds.Height > 0)
            {
                return border;
            }
        }

        return null;
    }

    private static Button? FindAssignOption(MainWindow window, string name)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Button button
                && button.Classes.Contains("assign-option")
                && button.Bounds.Height > 0
                && OptionName(button) == name)
            {
                return button;
            }
        }

        return null;
    }

    private static string? OptionName(Button button)
    {
        foreach (var visual in button.GetVisualDescendants())
        {
            if (visual is TextBlock text && !string.IsNullOrWhiteSpace(text.Text) && text.Text != "ASSIGN TO")
            {
                return text.Text;
            }
        }

        return button.Content as string;
    }

    private static Point FindEmptyDismissPoint(MainWindow window, Border menu)
    {
        var candidates = new[]
        {
            new Point(window.Bounds.Width * 0.62, window.Bounds.Height * 0.42),
            new Point(window.Bounds.Width * 0.55, 220),
            new Point(180, 220)
        };

        for (var i = 0; i < candidates.Length; i++)
        {
            if (!ContainsPoint(menu, window, candidates[i]))
            {
                return candidates[i];
            }
        }

        return new Point(window.Bounds.Width - 40, 40);
    }

    private static bool ContainsPoint(Visual visual, Visual root, Point point)
    {
        var origin = visual.TranslatePoint(new Point(0, 0), root);
        if (origin is null)
        {
            return false;
        }

        return point.X >= origin.Value.X
            && point.Y >= origin.Value.Y
            && point.X <= origin.Value.X + visual.Bounds.Width
            && point.Y <= origin.Value.Y + visual.Bounds.Height;
    }

    private static Point CenterOf(Visual visual, Visual root)
    {
        var origin = visual.TranslatePoint(new Point(0, 0), root)
            ?? throw new InvalidOperationException("Could not map a control into window coordinates.");
        return new Point(
            origin.X + (visual.Bounds.Width / 2),
            origin.Y + (visual.Bounds.Height / 2));
    }

    private static BudgetLineViewModel? FindVisibleItem(CategoryDetailViewModel page, string name)
    {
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
}
