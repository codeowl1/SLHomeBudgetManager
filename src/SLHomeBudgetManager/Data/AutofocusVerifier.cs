using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Data;

internal static class AutofocusVerifier
{
    public static int Run()
    {
        var failures = 0;

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            })
            .WithInterFont()
            .SetupWithoutStarting();

        try
        {
            failures += VerifyCategoryPageFilters();
            failures += VerifyDashboardDrillDowns();
            failures += VerifyHistoryAndDashboardDoNotStealFocus();
            failures += VerifyAddAndEditItemFocus();
            failures += VerifySubcategoryAddFormFocus();
            failures += VerifyNewYearFocus();
            failures += VerifyKeepEditingRestoresFormFocus();
            failures += VerifyBulkAssignDoesNotStealFocus();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL autofocus verifier crashed: " + ex.Message);
            failures++;
        }

        if (failures == 0)
        {
            Console.WriteLine("Autofocus verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " autofocus verification check(s) failed.");
        return 1;
    }

    private static int VerifyCategoryPageFilters()
    {
        var failures = 0;
        var window = OpenWindow("dashboard");
        try
        {
            var vm = RequireViewModel(window);
            string[] pageIds =
            [
                SampleBudget.IncomeId,
                SampleBudget.LivingExpensesId,
                SampleBudget.DebtId,
                SampleBudget.SavingsId,
                SampleBudget.CharityId,
                SampleBudget.EntertainmentId
            ];

            for (var i = 0; i < pageIds.Length; i++)
            {
                vm.ShowPage(pageIds[i]);
                PumpUntilSettled(window);
                var filter = FindFilterBox(window);
                failures += Expect(filter is not null, pageIds[i] + " shows a filter input");
                failures += Expect(IsFocused(filter), pageIds[i] + " focuses the filter input");
            }

            vm.ShowPage(SampleBudget.IncomeId);
            PumpUntilSettled(window);
            var incomeFilter = FindFilterBox(window);
            failures += Expect(
                incomeFilter is not null && incomeFilter.Watermark == "Filter income sources",
                "income page filter watermark is Filter income sources");
            failures += Expect(IsFocused(incomeFilter), "reopening income still focuses the filter");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyDashboardDrillDowns()
    {
        var failures = 0;
        var window = OpenWindow("dashboard");
        try
        {
            var vm = RequireViewModel(window);

            vm.OpenCategoryCommand.Execute(SampleBudget.IncomeId);
            PumpUntilSettled(window);
            failures += Expect(vm.CurrentPageId == SampleBudget.IncomeId, "dashboard income row opens Income");
            failures += Expect(IsFocused(FindFilterBox(window)), "dashboard income row focuses the Income filter");

            vm.ShowPage(MainWindowViewModel.DashboardPageId);
            PumpUntilSettled(window);
            vm.OpenCategoryCommand.Execute(SampleBudget.DebtId);
            PumpUntilSettled(window);
            failures += Expect(vm.CurrentPageId == SampleBudget.DebtId, "outgoings by category opens Debt");
            failures += Expect(IsFocused(FindFilterBox(window)), "outgoings by category focuses the Debt filter");

            vm.ShowPage(MainWindowViewModel.DashboardPageId);
            PumpUntilSettled(window);
            vm.OpenSubcategoryCommand.Execute("supplements");
            PumpUntilSettled(window);
            failures += Expect(vm.CurrentPageId == SampleBudget.LivingExpensesId, "living subcategory card opens Living Expenses");
            failures += Expect(IsFocused(FindFilterBox(window)), "living subcategory drill-down focuses the filter");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyHistoryAndDashboardDoNotStealFocus()
    {
        var failures = 0;
        var window = OpenWindow("dashboard", historyPreview: true);
        try
        {
            var vm = RequireViewModel(window);
            failures += Expect(FindFilterBox(window) is null, "dashboard has no filter input");
            failures += Expect(FocusedTextBox(window) is null, "dashboard does not focus a text box");

            vm.ShowPage(MainWindowViewModel.HistoryPageId);
            PumpUntilSettled(window);
            var historyFilter = FindFilterBox(window);
            if (historyFilter is null)
            {
                failures += Expect(FocusedTextBox(window) is null, "history without a filter does not focus a text box");
            }
            else
            {
                failures += Expect(IsFocused(historyFilter), "history focuses its filter input");
            }
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyAddAndEditItemFocus()
    {
        var failures = 0;
        var window = OpenWindow(SampleBudget.LivingExpensesId);
        try
        {
            var vm = RequireViewModel(window);
            var page = RequireCategory(vm);
            PumpUntilSettled(window);
            failures += Expect(IsFocused(FindFilterBox(window)), "living expenses starts with the filter focused");

            page.BeginAdd();
            PumpUntilSettled(window);
            var nameBox = FindTextBoxByWatermark(window, "Item name");
            failures += Expect(page.Editor.IsOpen && !page.Editor.IsEditing, "add-item panel opens");
            failures += Expect(IsFocused(nameBox), "add-item panel focuses the item name field");
            failures += Expect(!IsFocused(FindFilterBox(window)), "add-item panel takes priority over the filter");

            page.Editor.CancelCommand.Execute(null);
            PumpUntilSettled(window);
            failures += Expect(!page.Editor.IsOpen, "cancel closes the add-item panel");
            failures += Expect(IsFocused(FindFilterBox(window)), "closing add-item returns focus to the filter");

            page.BeginAdd();
            PumpUntilSettled(window);
            failures += Expect(IsFocused(FindTextBoxByWatermark(window, "Item name")), "reopening add-item focuses the name field again");
            page.Editor.CancelCommand.Execute(null);
            PumpUntilSettled(window);

            var firstId = FindVisibleItemId(page, 0);
            var secondId = FindVisibleItemId(page, 1);
            failures += Expect(firstId is not null && secondId is not null, "living expenses has two items to edit");
            if (firstId is null || secondId is null)
            {
                return failures;
            }

            page.EditItemCommand.Execute(firstId);
            PumpUntilSettled(window);
            var amountBox = FindTextBoxByWatermark(window, "0.00");
            failures += Expect(page.Editor.IsEditing, "edit-item panel opens");
            failures += Expect(IsFocused(amountBox), "edit-item panel focuses the amount field");
            failures += Expect(!IsFocused(FindTextBoxByWatermark(window, "Item name")), "edit-item panel does not focus the item name field");
            failures += Expect(IsFullySelected(amountBox), "edit-item selects the existing amount");
            failures += Expect(!vm.HasUnsavedChanges, "focusing the edit-item amount does not mark the form dirty");

            page.EditItemCommand.Execute(secondId);
            PumpUntilSettled(window);
            amountBox = FindTextBoxByWatermark(window, "0.00");
            failures += Expect(page.Editor.ItemId == secondId, "switching edit targets the second item");
            failures += Expect(IsFocused(amountBox), "switching from one edited item to another refocuses the amount field");
            failures += Expect(IsFullySelected(amountBox), "switching edited items selects the new amount");
            failures += Expect(
                amountBox is not null && string.Equals(amountBox.Text, page.Editor.AmountText, StringComparison.Ordinal),
                "switched edit field shows the second item amount");
            failures += Expect(!vm.HasUnsavedChanges, "switching edited items and focusing amount does not mark the form dirty");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifySubcategoryAddFormFocus()
    {
        var failures = 0;
        var window = OpenWindow(SampleBudget.LivingExpensesId);
        try
        {
            var vm = RequireViewModel(window);
            var page = RequireCategory(vm);

            page.BeginManageSubcategories();
            PumpUntilSettled(window);
            failures += Expect(page.Manager.IsOpen, "manage subcategories opens");
            failures += Expect(
                !IsFocused(FindTextBoxByWatermark(window, "New subcategory name")),
                "opening manage subcategories does not focus the closed add form");

            page.Manager.ShowAddForm();
            PumpUntilSettled(window);
            var nameBox = FindTextBoxByWatermark(window, "New subcategory name");
            failures += Expect(page.Manager.IsAddFormOpen, "new subcategory form opens");
            failures += Expect(IsFocused(nameBox), "new subcategory form focuses the name field");

            page.Manager.CancelAddCommand.Execute(null);
            PumpUntilSettled(window);
            page.Manager.ShowAddForm();
            PumpUntilSettled(window);
            failures += Expect(
                IsFocused(FindTextBoxByWatermark(window, "New subcategory name")),
                "reopening the new subcategory form focuses the name field again");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyNewYearFocus()
    {
        var failures = 0;
        var window = OpenWindow("dashboard", historyPreview: true);
        try
        {
            var vm = RequireViewModel(window);
            vm.OpenNewYearCommand.Execute(null);
            PumpUntilSettled(window);
            var yearBox = FindNewYearBox(window);
            failures += Expect(vm.IsNewYearVisible, "new year modal opens");
            failures += Expect(IsFocused(yearBox), "new year modal focuses the year field");
            failures += Expect(IsFullySelected(yearBox), "new year modal selects the existing year text");

            vm.CloseNewYearCommand.Execute(null);
            PumpUntilSettled(window);
            vm.OpenNewYearCommand.Execute(null);
            PumpUntilSettled(window);
            failures += Expect(IsFocused(FindNewYearBox(window)), "reopening the new year modal focuses the year field again");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyKeepEditingRestoresFormFocus()
    {
        var failures = 0;
        var window = OpenWindow(SampleBudget.LivingExpensesId);
        try
        {
            var vm = RequireViewModel(window);
            var page = RequireCategory(vm);
            page.BeginAdd();
            PumpUntilSettled(window);
            page.Editor.Name = "Garden mulch";
            vm.ShowPage(MainWindowViewModel.DashboardPageId);
            PumpUntilSettled(window);
            failures += Expect(vm.IsUnsavedChangesVisible, "dirty add-item panel prompts before leaving");

            vm.KeepEditingCommand.Execute(null);
            PumpUntilSettled(window);
            failures += Expect(!vm.IsUnsavedChangesVisible, "keep editing closes the unsaved changes modal");
            failures += Expect(page.Editor.IsOpen, "keep editing leaves the add-item panel open");
            failures += Expect(
                IsFocused(FindTextBoxByWatermark(window, "Item name")),
                "keep editing restores focus to the item name field");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyBulkAssignDoesNotStealFocus()
    {
        var failures = 0;
        var window = OpenWindow(SampleBudget.LivingExpensesId, bulkAssignPreview: true);
        try
        {
            var vm = RequireViewModel(window);
            var page = RequireCategory(vm);
            PumpUntilSettled(window);
            var filter = FindFilterBox(window);
            failures += Expect(IsFocused(filter), "living expenses focuses the filter before bulk assign");

            page.EnterSelectMode();
            PumpUntilSettled(window);
            failures += Expect(page.IsSelectMode, "bulk assign mode opens");
            failures += Expect(!page.Editor.IsOpen, "bulk assign does not open the add-item panel");
            var itemNameBox = FindTextBoxByWatermark(window, "Item name");
            failures += Expect(
                itemNameBox is null || !itemNameBox.IsVisible,
                "bulk assign does not show the item name field");
            failures += Expect(
                FocusedTextBox(window) is null || IsFocused(FindFilterBox(window)),
                "bulk assign does not move focus onto another text box");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static MainWindow OpenWindow(
        string pageId,
        bool historyPreview = false,
        bool bulkAssignPreview = false)
    {
        var window = App.CreateMainWindow(
            pageId,
            checkForUpdatesOnStartup: false,
            historyPreview: historyPreview,
            bulkAssignPreview: bulkAssignPreview);
        window.Width = 1440;
        window.Height = 980;
        window.WindowState = WindowState.Normal;
        window.Show();
        PumpUntilSettled(window);
        return window;
    }

    private static void PumpUntilSettled(MainWindow window)
    {
        for (var i = 0; i < 12; i++)
        {
            Pump();
        }

        _ = window;
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static MainWindowViewModel RequireViewModel(MainWindow window)
        => window.DataContext as MainWindowViewModel
            ?? throw new InvalidOperationException("Main window view model missing.");

    private static CategoryDetailViewModel RequireCategory(MainWindowViewModel vm)
        => vm.CategoryPage ?? throw new InvalidOperationException("Category page missing.");

    private static TextBox? FocusedTextBox(MainWindow window)
        => window.FocusManager?.GetFocusedElement() as TextBox;

    private static TextBox? FindFilterBox(MainWindow window)
        => InputFocus.FindFilterBox(window);

    private static TextBox? FindNewYearBox(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is TextBox box
                && box.IsEffectivelyVisible
                && box.Bounds.Height > 0
                && box.Classes.Contains("search")
                && string.IsNullOrWhiteSpace(box.Watermark)
                && box.MinWidth >= 160)
            {
                return box;
            }
        }

        return null;
    }

    private static TextBox? FindTextBoxByWatermark(MainWindow window, string watermark)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is TextBox box
                && box.IsEffectivelyVisible
                && string.Equals(box.Watermark, watermark, StringComparison.Ordinal))
            {
                return box;
            }
        }

        return null;
    }

    private static string? FindVisibleItemId(CategoryDetailViewModel page, int index)
    {
        var seen = 0;
        if (page.VisibleLines.Count > 0)
        {
            return index < page.VisibleLines.Count ? page.VisibleLines[index].Id : null;
        }

        for (var s = 0; s < page.VisibleSections.Count; s++)
        {
            var lines = page.VisibleSections[s].Lines;
            for (var i = 0; i < lines.Count; i++)
            {
                if (seen == index)
                {
                    return lines[i].Id;
                }

                seen++;
            }
        }

        return null;
    }

    private static bool IsFocused(TextBox? box)
        => box is not null && box.IsEffectivelyVisible && box.IsFocused;

    private static bool IsFullySelected(TextBox? box)
    {
        if (box is null)
        {
            return false;
        }

        var length = box.Text?.Length ?? 0;
        return length > 0 && box.SelectionStart == 0 && box.SelectionEnd == length;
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
