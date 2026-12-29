using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.ViewModels;

namespace SLHomeBudgetManager.Data;

internal static class UnsavedChangesVerifier
{
    public static int Run()
    {
        var failures = 0;

        try
        {
            failures += VerifyItemEditorDirtyDetection();
            failures += VerifyCleanNavigationHasNoPrompt();
            failures += VerifyKeepEditingCancelsNavigation();
            failures += VerifyDiscardProceeds();
            failures += VerifyGuardedRoutes();
            failures += VerifySubcategoryAddFormDirtyDetection();
            failures += VerifyExistingSubcategoryEditsSaveInstantly();
            failures += VerifyWindowCloseGuard();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL unsaved changes verifier crashed: " + ex.Message);
            failures++;
        }

        if (failures == 0)
        {
            Console.WriteLine("Unsaved changes verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " unsaved changes verification check(s) failed.");
        return 1;
    }

    private static int VerifyItemEditorDirtyDetection()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);

        page.BeginAdd();
        failures += Expect(!page.Editor.IsDirty, "fresh add-item panel is clean");
        failures += Expect(!vm.HasUnsavedChanges, "fresh add-item panel does not mark the window dirty");

        page.Editor.Name = "Garden mulch";
        failures += Expect(page.Editor.IsDirty, "changing the add-item name marks the editor dirty");
        page.Editor.CancelCommand.Execute(null);

        page.BeginAdd();
        page.Editor.AmountText = "180";
        failures += Expect(page.Editor.IsDirty, "changing the add-item amount marks the editor dirty");
        page.Editor.CancelCommand.Execute(null);

        page.BeginAdd();
        var openedPeriod = page.Editor.Period;
        var nextPeriod = openedPeriod == BudgetPeriod.Weekly ? "Monthly" : "Weekly";
        page.Editor.SelectPeriodCommand.Execute(nextPeriod);
        failures += Expect(page.Editor.IsDirty, "changing the add-item input period marks the editor dirty");
        page.Editor.CancelCommand.Execute(null);

        page.BeginAdd();
        failures += Expect(page.Editor.ShowSubcategoryPicker, "living expenses add-item shows the subcategory picker");
        var other = FindOtherSubcategory(page);
        failures += Expect(other is not null, "living expenses has another subcategory to pick");
        if (other is not null)
        {
            page.Editor.SelectedSubcategory = other;
            failures += Expect(page.Editor.IsDirty, "changing the add-item subcategory marks the editor dirty");
        }

        page.Editor.CancelCommand.Execute(null);

        var itemId = FindFirstItemId(page);
        failures += Expect(itemId is not null, "living expenses has an item to edit");
        if (itemId is not null)
        {
            page.EditItemCommand.Execute(itemId);
            failures += Expect(page.Editor.IsOpen && page.Editor.IsEditing, "edit-item panel opens");
            failures += Expect(!page.Editor.IsDirty, "fresh edit-item panel is clean");
            page.Editor.Name = page.Editor.Name + " XL";
            failures += Expect(page.Editor.IsDirty, "changing the edit-item name marks the editor dirty");
            page.Editor.AmountText = "1";
            failures += Expect(page.Editor.IsDirty, "changing the edit-item amount keeps the editor dirty");
            page.Editor.CancelCommand.Execute(null);
            failures += Expect(!page.Editor.IsOpen, "cancel closes a dirty edit-item panel without a prompt");
            failures += Expect(!vm.IsUnsavedChangesVisible, "cancel does not open the unsaved changes modal");
        }

        return failures;
    }

    private static int VerifyCleanNavigationHasNoPrompt()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginAdd();
        failures += Expect(page.Editor.IsOpen && !page.Editor.IsDirty, "clean add-item panel is open before navigation");

        vm.ShowPage(MainWindowViewModel.DashboardPageId);
        failures += Expect(!vm.IsUnsavedChangesVisible, "clean add-item panel navigates with no prompt");
        failures += Expect(vm.CurrentPageId == MainWindowViewModel.DashboardPageId, "clean navigation reaches the dashboard");
        failures += Expect(vm.CategoryPage is null, "clean navigation closes the category page");
        return failures;
    }

    private static int VerifyKeepEditingCancelsNavigation()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Garden mulch";
        page.Editor.AmountText = "180";

        vm.ShowPage(MainWindowViewModel.DashboardPageId);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty add-item panel prompts before leaving");
        failures += Expect(
            vm.UnsavedChangesMessage == "You have unsaved changes to \"Garden mulch\". Discard them?",
            "unsaved changes message quotes the item name");
        failures += Expect(vm.CurrentPageId == SampleBudget.LivingExpensesId, "dirty navigation stays on the category until confirmed");
        failures += Expect(page.Editor.IsOpen, "dirty navigation leaves the add-item panel open");
        failures += Expect(page.Editor.Name == "Garden mulch", "dirty navigation keeps the typed item name");

        vm.KeepEditingCommand.Execute(null);
        failures += Expect(!vm.IsUnsavedChangesVisible, "keep editing closes the unsaved changes modal");
        failures += Expect(vm.CurrentPageId == SampleBudget.LivingExpensesId, "keep editing cancels dashboard navigation");
        failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.Editor.IsOpen, "keep editing leaves the add-item panel open");
        failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.Editor.Name == "Garden mulch", "keep editing leaves the typed item name");
        failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.Editor.AmountText == "180", "keep editing leaves the typed amount");
        return failures;
    }

    private static int VerifyDiscardProceeds()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        var beforeCount = vm.Snapshot.FindCategory(SampleBudget.LivingExpensesId)!.ItemCount;
        page.BeginAdd();
        page.Editor.Name = "Garden mulch";
        page.Editor.AmountText = "180";

        vm.ShowPage(MainWindowViewModel.HistoryPageId);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty add-item panel prompts before opening history");
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(!vm.IsUnsavedChangesVisible, "discard closes the unsaved changes modal");
        failures += Expect(vm.CurrentPageId == MainWindowViewModel.HistoryPageId, "discard continues history navigation");
        failures += Expect(vm.CategoryPage is null, "discard closes the category page");
        failures += Expect(
            vm.Snapshot.FindCategory(SampleBudget.LivingExpensesId)!.ItemCount == beforeCount,
            "discard does not save the unfinished item");
        return failures;
    }

    private static int VerifyGuardedRoutes()
    {
        var failures = 0;

        failures += VerifyGuardedRoute(
            "sidebar category navigation",
            vm => vm.ShowPage(SampleBudget.IncomeId),
            vm => vm.CurrentPageId == SampleBudget.LivingExpensesId,
            vm => vm.CurrentPageId == SampleBudget.IncomeId);

        failures += VerifyGuardedRoute(
            "dashboard back navigation",
            vm => vm.CategoryPage!.GoBackCommand.Execute(null),
            vm => vm.CurrentPageId == SampleBudget.LivingExpensesId,
            vm => vm.CurrentPageId == MainWindowViewModel.DashboardPageId);

        failures += VerifyYearSwitchGuard();
        failures += VerifyNewYearGuard();
        failures += VerifyDeleteYearGuard();
        failures += VerifyManageSubcategoriesGuard();
        failures += VerifyBulkAssignGuard();
        failures += VerifyStartFreshGuard();
        failures += VerifyExportBackupGuard();
        failures += VerifyLoadBackupGuard();
        failures += VerifyDownloadInstallGuard();
        failures += VerifyCheckForUpdatesStaysUnguarded();
        return failures;
    }

    private static int VerifyYearSwitchGuard()
    {
        var failures = 0;
        var vm = CreateHistoryLivingExpensesWindow();
        var otherYear = FindOtherYear(vm);
        failures += Expect(otherYear is not null, "history preview has another year to switch to");
        if (otherYear is null)
        {
            return failures + 1;
        }

        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Year switch item";
        var activeYear = vm.Archive.ActiveYear;

        vm.SelectYearCommand.Execute(otherYear.Value);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty editor prompts before switching year");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(vm.Archive.ActiveYear == activeYear, "keep editing cancels the year switch");
        failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.Editor.IsOpen, "keep editing leaves the editor open after a year switch attempt");

        vm.SelectYearCommand.Execute(otherYear.Value);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(!vm.IsUnsavedChangesVisible, "discard closes the modal before switching year");
        failures += Expect(vm.Archive.ActiveYear == otherYear.Value, "discard continues the year switch");
        return failures;
    }

    private static int VerifyNewYearGuard()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "New year item";

        vm.OpenNewYearCommand.Execute(null);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty editor prompts before adding a year");
        failures += Expect(!vm.IsNewYearVisible, "add-year modal stays closed while unsaved changes are pending");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(!vm.IsNewYearVisible, "keep editing cancels adding a year");
        failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.Editor.IsOpen, "keep editing leaves the editor open after add year");

        vm.OpenNewYearCommand.Execute(null);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(vm.IsNewYearVisible, "discard continues adding a year");
        failures += Expect(vm.CategoryPage is not null && !vm.CategoryPage.Editor.IsOpen, "discard closes the editor before adding a year");
        return failures;
    }

    private static int VerifyDeleteYearGuard()
    {
        var failures = 0;
        var vm = CreateHistoryLivingExpensesWindow();
        failures += Expect(vm.CanDeleteActiveYear, "history preview can delete the active year");
        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Delete year item";

        vm.OpenDeleteYearCommand.Execute(null);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty editor prompts before deleting a year");
        failures += Expect(!vm.IsDeleteYearVisible, "delete-year modal stays closed while unsaved changes are pending");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(!vm.IsDeleteYearVisible, "keep editing cancels deleting a year");

        vm.OpenDeleteYearCommand.Execute(null);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(vm.IsDeleteYearVisible, "discard continues deleting a year");
        return failures;
    }

    private static int VerifyManageSubcategoriesGuard()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Manage item";

        page.ManageSubcategoriesCommand.Execute(null);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty editor prompts before opening manage subcategories");
        failures += Expect(!page.Manager.IsOpen, "manage subcategories stays closed while unsaved changes are pending");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(page.Editor.IsOpen && !page.Manager.IsOpen, "keep editing cancels opening manage subcategories");

        page.ManageSubcategoriesCommand.Execute(null);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(!page.Editor.IsOpen, "discard closes the editor before manage subcategories");
        failures += Expect(page.Manager.IsOpen, "discard continues opening manage subcategories");
        return failures;
    }

    private static int VerifyBulkAssignGuard()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Bulk assign item";

        page.EnterSelectMode();
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty editor prompts before entering bulk assign");
        failures += Expect(!page.IsSelectMode, "bulk assign stays closed while unsaved changes are pending");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(page.Editor.IsOpen && !page.IsSelectMode, "keep editing cancels entering bulk assign");

        page.EnterSelectMode();
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(!page.Editor.IsOpen, "discard closes the editor before bulk assign");
        failures += Expect(page.IsSelectMode, "discard continues entering bulk assign");
        return failures;
    }

    private static int VerifyStartFreshGuard()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Start fresh item";

        vm.OpenStartFreshCommand.Execute(null);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty editor prompts before start fresh");
        failures += Expect(!vm.IsStartFreshVisible, "start fresh stays closed while unsaved changes are pending");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(!vm.IsStartFreshVisible, "keep editing cancels start fresh");

        vm.OpenStartFreshCommand.Execute(null);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(vm.IsStartFreshVisible, "discard continues start fresh");
        return failures;
    }

    private static int VerifyExportBackupGuard()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Back up item";
        var exportRequested = 0;
        vm.ExportBackupRequested += (_, _) => exportRequested++;

        vm.ExportBackupCommand.Execute(null);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty editor prompts before back up data");
        failures += Expect(exportRequested == 0, "back up data does not start while unsaved changes are pending");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(exportRequested == 0, "keep editing cancels back up data");
        failures += Expect(page.Editor.IsOpen && page.Editor.Name == "Back up item", "keep editing leaves the dirty editor open after back up data");

        vm.ExportBackupCommand.Execute(null);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(exportRequested == 1, "discard continues back up data");
        failures += Expect(!page.Editor.IsOpen, "discard closes the editor before back up data");

        vm = CreateLivingExpensesWindow();
        page = RequireCategory(vm);
        page.BeginAdd();
        exportRequested = 0;
        vm.ExportBackupRequested += (_, _) => exportRequested++;
        vm.ExportBackupCommand.Execute(null);
        failures += Expect(!vm.IsUnsavedChangesVisible, "clean editor backs up with no prompt");
        failures += Expect(exportRequested == 1, "clean editor starts back up data immediately");
        failures += Expect(page.Editor.IsOpen, "clean back up data leaves the editor open");

        vm = CreateLivingExpensesWindow();
        page = RequireCategory(vm);
        page.BeginManageSubcategories();
        page.Manager.ShowAddForm();
        page.Manager.NewName = "Pets";
        exportRequested = 0;
        vm.ExportBackupRequested += (_, _) => exportRequested++;
        vm.ExportBackupCommand.Execute(null);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty new subcategory form prompts before back up data");
        failures += Expect(exportRequested == 0, "dirty subcategory form does not start back up data while pending");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(page.Manager.IsAddFormOpen && page.Manager.NewName == "Pets", "keep editing leaves the dirty subcategory form open after back up data");
        vm.ExportBackupCommand.Execute(null);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(exportRequested == 1, "discard continues back up data from a dirty subcategory form");
        failures += Expect(!page.Manager.IsOpen, "discard closes manage subcategories before back up data");
        return failures;
    }

    private static int VerifyLoadBackupGuard()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Load backup item";
        var loadRequested = 0;
        vm.LoadBackupRequested += (_, _) => loadRequested++;

        vm.LoadBackupCommand.Execute(null);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty editor prompts before load backup");
        failures += Expect(loadRequested == 0, "load backup does not start while unsaved changes are pending");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(loadRequested == 0, "keep editing cancels load backup");

        vm.LoadBackupCommand.Execute(null);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(loadRequested == 1, "discard continues load backup");
        return failures;
    }

    private static int VerifyDownloadInstallGuard()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        vm.ShowPreviewUpdate(
            new SLHomeBudgetManager.Updates.GitHubRelease
            {
                TagName = "v9.9.9",
                Name = "v9.9.9",
                HtmlUrl = "https://github.com/codeowl1/SLHomeBudgetManager/releases/tag/v9.9.9"
            },
            "v9.9.9");
        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Update item";

        vm.DownloadAndInstallCommand.Execute(null);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty editor prompts before download and install");
        failures += Expect(!vm.IsInstallingUpdate, "download and install does not start while unsaved changes are pending");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(!vm.IsInstallingUpdate, "keep editing cancels download and install");
        failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.Editor.IsOpen, "keep editing leaves the editor open after download and install");
        return failures;
    }

    private static int VerifyCheckForUpdatesStaysUnguarded()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Update check item";

        failures += Expect(vm.CheckForUpdatesCommand.CanExecute(null), "check for updates stays available with a dirty editor");
        vm.CheckForUpdatesCommand.Execute(null);
        failures += Expect(!vm.IsUnsavedChangesVisible, "check for updates does not prompt for unsaved changes");
        failures += Expect(page.Editor.IsOpen && page.Editor.Name == "Update check item", "check for updates leaves the dirty editor open");
        return failures;
    }

    private static int VerifySubcategoryAddFormDirtyDetection()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginManageSubcategories();
        page.Manager.ShowAddForm();
        failures += Expect(page.Manager.IsAddFormOpen, "new subcategory form opens");
        failures += Expect(!page.Manager.IsAddFormDirty, "fresh new subcategory form is clean");
        failures += Expect(!vm.HasUnsavedChanges, "fresh new subcategory form does not mark the window dirty");

        vm.ShowPage(MainWindowViewModel.DashboardPageId);
        failures += Expect(!vm.IsUnsavedChangesVisible, "clean new subcategory form navigates with no prompt");
        failures += Expect(vm.CurrentPageId == MainWindowViewModel.DashboardPageId, "clean subcategory navigation reaches the dashboard");

        vm = CreateLivingExpensesWindow();
        page = RequireCategory(vm);
        page.BeginManageSubcategories();
        page.Manager.ShowAddForm();
        page.Manager.NewName = "Pets";
        failures += Expect(page.Manager.IsAddFormDirty, "typing a new subcategory name marks the form dirty");

        vm.ShowPage(MainWindowViewModel.DashboardPageId);
        failures += Expect(vm.IsUnsavedChangesVisible, "typed new subcategory name prompts before leaving");
        failures += Expect(
            vm.UnsavedChangesMessage == "You have unsaved changes to \"Pets\". Discard them?",
            "unsaved subcategory message quotes the typed name");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(vm.CurrentPageId == SampleBudget.LivingExpensesId, "keep editing cancels subcategory navigation");
        failures += Expect(page.Manager.IsAddFormOpen && page.Manager.NewName == "Pets", "keep editing leaves the typed subcategory name");

        vm.ShowPage(MainWindowViewModel.HistoryPageId);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(vm.CurrentPageId == MainWindowViewModel.HistoryPageId, "discard continues navigation from a dirty subcategory form");
        failures += Expect(
            !vm.Snapshot.FindCategory(SampleBudget.LivingExpensesId)!.HasSubcategoryName("Pets"),
            "discard does not save the unfinished subcategory");

        vm = CreateLivingExpensesWindow();
        page = RequireCategory(vm);
        page.BeginManageSubcategories();
        page.Manager.ShowAddForm();
        var otherSwatch = FindOtherNewSwatch(page);
        failures += Expect(otherSwatch is not null, "new subcategory form has another colour swatch");
        if (otherSwatch is not null)
        {
            page.Manager.SelectNewColourCommand.Execute(otherSwatch);
            failures += Expect(page.Manager.IsAddFormDirty, "changing the new subcategory colour marks the form dirty");
            vm.ShowPage(MainWindowViewModel.DashboardPageId);
            failures += Expect(vm.IsUnsavedChangesVisible, "changed new subcategory colour prompts before leaving");
            failures += Expect(
                vm.UnsavedChangesMessage == "You have unsaved changes to \"New subcategory\". Discard them?",
                "colour-only subcategory changes use the New subcategory label");
            vm.KeepEditingCommand.Execute(null);
            failures += Expect(page.Manager.IsAddFormOpen, "keep editing leaves the recoloured subcategory form open");
        }

        page.Manager.CancelAddCommand.Execute(null);
        failures += Expect(!page.Manager.IsAddFormOpen, "cancel closes the new subcategory form without a prompt");
        failures += Expect(!vm.IsUnsavedChangesVisible, "cancel on the new subcategory form does not open the unsaved changes modal");

        page.Manager.ShowAddForm();
        page.Manager.NewName = "Garden";
        page.Manager.CloseCommand.Execute(null);
        failures += Expect(vm.IsUnsavedChangesVisible, "closing manage subcategories prompts when the add form is dirty");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(page.Manager.IsOpen && page.Manager.IsAddFormOpen, "keep editing leaves manage subcategories open");
        page.Manager.CloseCommand.Execute(null);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(!page.Manager.IsOpen, "discard closes manage subcategories");
        return failures;
    }

    private static int VerifyExistingSubcategoryEditsSaveInstantly()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        var living = vm.Snapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        page.BeginManageSubcategories();
        failures += Expect(page.Manager.Rows.Count > 0, "manage subcategories lists existing groups");
        if (page.Manager.Rows.Count == 0)
        {
            return failures + 1;
        }

        var row = page.Manager.Rows[0];
        var originalName = row.Name;
        var originalFill = row.FillHex;
        row.Name = originalName + " edited";
        failures += Expect(
            living.FindSubcategory(row.Id)?.Name == originalName + " edited",
            "renaming an existing subcategory saves immediately");
        failures += Expect(!page.Manager.IsAddFormDirty, "an instant rename does not dirty the add form");
        failures += Expect(!vm.HasUnsavedChanges, "an instant rename does not mark the window dirty");

        var otherSwatch = FindOtherRowSwatch(row);
        failures += Expect(otherSwatch is not null, "existing subcategory has another colour swatch");
        if (otherSwatch is not null)
        {
            row.SelectColourCommand.Execute(otherSwatch);
            failures += Expect(
                living.FindSubcategory(row.Id)?.FillHex == otherSwatch.FillHex,
                "recolouring an existing subcategory saves immediately");
            failures += Expect(!vm.HasUnsavedChanges, "an instant recolour does not mark the window dirty");
        }

        vm.ShowPage(MainWindowViewModel.DashboardPageId);
        failures += Expect(!vm.IsUnsavedChangesVisible, "leaving after instant subcategory rename or recolour shows no prompt");
        failures += Expect(vm.CurrentPageId == MainWindowViewModel.DashboardPageId, "instant subcategory edits still allow navigation");
        failures += Expect(
            living.FindSubcategory(row.Id)?.Name == originalName + " edited",
            "instant rename remains saved after leaving");
        if (otherSwatch is not null)
        {
            failures += Expect(
                living.FindSubcategory(row.Id)?.FillHex == otherSwatch.FillHex,
                "instant recolour remains saved after leaving");
        }

        failures += Expect(originalFill.Length > 0, "existing subcategory started with a fill colour");
        return failures;
    }

    private static int VerifyWindowCloseGuard()
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginAdd();
        failures += Expect(!vm.HasUnsavedChanges, "clean editor allows the window to close");
        vm.RequestWindowClose();
        failures += Expect(vm.WindowCloseRequested, "clean window close proceeds");
        failures += Expect(!vm.IsUnsavedChangesVisible, "clean window close shows no prompt");

        vm = CreateLivingExpensesWindow();
        page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Close window item";
        vm.RequestWindowClose();
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty editor prompts before closing the window");
        failures += Expect(!vm.WindowCloseRequested, "keep-pending window close does not proceed");
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(!vm.WindowCloseRequested, "keep editing cancels window close");
        failures += Expect(page.Editor.IsOpen && page.Editor.Name == "Close window item", "keep editing leaves the editor open after a close attempt");

        vm.RequestWindowClose();
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(vm.WindowCloseRequested, "discard continues window close");
        failures += Expect(!page.Editor.IsOpen, "discard closes the editor before the window closes");
        return failures;
    }

    private static int VerifyGuardedRoute(
        string routeName,
        Action<MainWindowViewModel> leave,
        Func<MainWindowViewModel, bool> stayed,
        Func<MainWindowViewModel, bool> arrived)
    {
        var failures = 0;
        var vm = CreateLivingExpensesWindow();
        var page = RequireCategory(vm);
        page.BeginAdd();
        page.Editor.Name = "Route item";

        leave(vm);
        failures += Expect(vm.IsUnsavedChangesVisible, "dirty editor prompts before " + routeName);
        vm.KeepEditingCommand.Execute(null);
        failures += Expect(stayed(vm), "keep editing cancels " + routeName);
        failures += Expect(vm.CategoryPage is not null && vm.CategoryPage.Editor.IsOpen, "keep editing leaves the editor open after " + routeName);

        leave(vm);
        vm.DiscardUnsavedChangesCommand.Execute(null);
        failures += Expect(!vm.IsUnsavedChangesVisible, "discard closes the modal after " + routeName);
        failures += Expect(arrived(vm), "discard continues " + routeName);
        return failures;
    }

    private static MainWindowViewModel CreateLivingExpensesWindow()
    {
        var vm = new MainWindowViewModel(SampleBudget.Create(), store: null, checkForUpdatesOnStartup: false);
        vm.ShowPage(SampleBudget.LivingExpensesId);
        return vm;
    }

    private static MainWindowViewModel CreateHistoryLivingExpensesWindow()
    {
        var vm = new MainWindowViewModel(SampleBudget.CreateHistoryPreview(), checkForUpdatesOnStartup: false);
        vm.ShowPage(SampleBudget.LivingExpensesId);
        return vm;
    }

    private static CategoryDetailViewModel RequireCategory(MainWindowViewModel vm)
        => vm.CategoryPage ?? throw new InvalidOperationException("Category page missing.");

    private static string? FindFirstItemId(CategoryDetailViewModel page)
    {
        if (page.VisibleLines.Count > 0)
        {
            return page.VisibleLines[0].Id;
        }

        for (var i = 0; i < page.VisibleSections.Count; i++)
        {
            if (page.VisibleSections[i].Lines.Count > 0)
            {
                return page.VisibleSections[i].Lines[0].Id;
            }
        }

        return null;
    }

    private static SubcategoryOptionViewModel? FindOtherSubcategory(CategoryDetailViewModel page)
    {
        var selectedId = page.Editor.SelectedSubcategory?.Id;
        for (var i = 0; i < page.Editor.Subcategories.Count; i++)
        {
            if (!string.Equals(page.Editor.Subcategories[i].Id, selectedId, StringComparison.Ordinal))
            {
                return page.Editor.Subcategories[i];
            }
        }

        return null;
    }

    private static ColourSwatchViewModel? FindOtherNewSwatch(CategoryDetailViewModel page)
    {
        for (var i = 0; i < page.Manager.NewSwatches.Count; i++)
        {
            if (!page.Manager.NewSwatches[i].IsSelected)
            {
                return page.Manager.NewSwatches[i];
            }
        }

        return null;
    }

    private static ColourSwatchViewModel? FindOtherRowSwatch(ManagedSubcategoryViewModel row)
    {
        for (var i = 0; i < row.Swatches.Count; i++)
        {
            if (!row.Swatches[i].IsSelected)
            {
                return row.Swatches[i];
            }
        }

        return null;
    }

    private static int? FindOtherYear(MainWindowViewModel vm)
    {
        for (var i = 0; i < vm.YearOptions.Count; i++)
        {
            if (!vm.YearOptions[i].IsSelected)
            {
                return vm.YearOptions[i].Year;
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
