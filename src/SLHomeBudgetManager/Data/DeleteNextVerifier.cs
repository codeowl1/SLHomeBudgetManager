using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Data;

internal static class DeleteNextVerifier
{
    public static int Run()
    {
        var failures = 0;

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();

        try
        {
            failures += VerifyControlVisibilityAndCancel();
            failures += VerifyConfirmAdvancesAndTotals();
            failures += VerifyFilterLastItemAndEmpty();
            failures += VerifyNarrowLayoutAndValidation();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL delete next verifier crashed: " + ex);
            failures++;
        }

        if (failures == 0)
        {
            Console.WriteLine("Delete next verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " delete next verification check(s) failed.");
        return 1;
    }

    private static int VerifyControlVisibilityAndCancel()
    {
        var failures = 0;
        var window = OpenLivingExpenses(1440, 900);
        try
        {
            var vm = RequireViewModel(window);
            var page = RequireCategory(vm);
            var ids = CollectDisplayedItemIds(page);
            failures += Expect(ids.Count >= 3, "living expenses has items for delete and next");

            page.BeginAdd();
            Pump(window);
            failures += Expect(!page.ShowDeleteAndNext, "add-item panel hides delete and next");
            failures += Expect(FindButton(window, "Delete and go to next") is null, "add-item panel does not show the delete control");
            page.Editor.CancelCommand.Execute(null);
            Pump(window);

            page.EditItemCommand.Execute(ids[1]);
            Pump(window);
            failures += Expect(page.ShowDeleteAndNext, "edit-item panel shows delete and next");
            failures += Expect(page.DeleteAndNextLabel == "Delete & next", "middle item uses the delete and next label");
            var button = FindButton(window, "Delete and go to next");
            failures += Expect(button is not null && button.IsEffectivelyVisible, "edit form shows the delete and next control");

            page.Editor.AmountText = "777";
            page.DeleteAndNextCommand.Execute(null);
            Pump(window);
            failures += Expect(vm.IsItemDeleteConfirmVisible, "delete and next opens the existing confirmation modal");
            failures += Expect(vm.ItemDeleteConfirmText.Contains(page.Editor.Name, StringComparison.Ordinal), "confirmation names the item being edited");
            failures += Expect(page.Editor.IsOpen && page.Editor.AmountText == "777", "opening confirmation leaves the dirty edit form in place");

            vm.CancelItemDeleteCommand.Execute(null);
            Pump(window);
            failures += Expect(!vm.IsItemDeleteConfirmVisible, "cancelling closes the confirmation modal");
            failures += Expect(page.Editor.IsOpen && page.Editor.ItemId == ids[1], "cancelling returns to the same edit form");
            failures += Expect(page.Editor.AmountText == "777", "cancelling keeps unsaved edits intact");
            failures += Expect(FindInputAmount(vm, ids[1]) != 777m, "cancelling does not save the discarded amount");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyConfirmAdvancesAndTotals()
    {
        var failures = 0;
        var window = OpenLivingExpenses(1440, 900);
        try
        {
            var vm = RequireViewModel(window);
            var page = RequireCategory(vm);
            var detail = RequireDetail(window);
            var ids = CollectDisplayedItemIds(page);
            var gasIndex = FindDisplayedIndexByName(page, "Gas");
            failures += Expect(gasIndex >= 0 && gasIndex < ids.Count - 1, "Gas has a following displayed item");
            if (gasIndex < 0 || gasIndex >= ids.Count - 1)
            {
                return failures;
            }

            var gasId = ids[gasIndex];
            var nextId = ids[gasIndex + 1];
            var beforeYearly = vm.Snapshot.FindCategory(SampleBudget.LivingExpensesId)!.YearlyAmount;
            var gasYearly = vm.Snapshot.FindCategory(SampleBudget.LivingExpensesId)!.FindItem(gasId, out _)!.YearlyAmount;

            detail.ScrollItemList(180);
            Pump(window);
            page.EditItemCommand.Execute(gasId);
            Pump(window);
            var scrollBefore = detail.ListScrollOffset;
            page.Editor.AmountText = "12";
            page.DeleteAndNextCommand.Execute(null);
            Pump(window);
            vm.ConfirmItemDeleteCommand.Execute(null);
            Pump(window);

            failures += Expect(!vm.IsItemDeleteConfirmVisible, "confirming closes the delete modal");
            failures += Expect(FindItem(vm, gasId) is null, "confirming deletes the edited item and discards unsaved edits");
            failures += Expect(page.Editor.IsOpen && page.Editor.ItemId == nextId, "confirming loads the next displayed item");
            failures += Expect(IsLineEditing(page, nextId), "the next item row is highlighted after delete and next");
            failures += Expect(IsAmountFocusedAndSelected(window), "delete and next focuses and selects the amount field");
            failures += Expect(scrollBefore > 40 && detail.ListScrollOffset > 40, "delete and next does not jump the list back to the top");
            failures += Expect(IsItemVisible(window, nextId), "delete and next keeps the next item in view");
            var afterYearly = vm.Snapshot.FindCategory(SampleBudget.LivingExpensesId)!.YearlyAmount;
            failures += Expect(afterYearly == beforeYearly - gasYearly, "delete and next updates the living yearly total");
            failures += Expect(page.SubtotalYearlyText == MoneyMath.Format(afterYearly), "delete and next refreshes the category yearly subtotal");
            failures += Expect(vm.Dashboard.LivingYearlyText == MoneyMath.Format(afterYearly), "delete and next refreshes the dashboard living yearly total");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyFilterLastItemAndEmpty()
    {
        var failures = 0;
        var window = OpenLivingExpenses(1440, 900);
        try
        {
            var vm = RequireViewModel(window);
            var page = RequireCategory(vm);
            page.SearchText = "Insurance";
            Pump(window);
            var filtered = CollectDisplayedItemIds(page);
            failures += Expect(filtered.Count >= 2, "insurance filter leaves at least two items");
            if (filtered.Count >= 2)
            {
                page.EditItemCommand.Execute(filtered[0]);
                Pump(window);
                page.DeleteAndNextCommand.Execute(null);
                Pump(window);
                vm.ConfirmItemDeleteCommand.Execute(null);
                Pump(window);
                failures += Expect(page.Editor.ItemId == filtered[1], "delete and next follows the filtered display order");
            }

            page.Editor.CancelCommand.Execute(null);
            page.SearchText = "Gas";
            Pump(window);
            var only = CollectDisplayedItemIds(page);
            failures += Expect(only.Count == 1, "filtering to Gas leaves one displayed row");
            if (only.Count == 1)
            {
                page.EditItemCommand.Execute(only[0]);
                Pump(window);
                failures += Expect(page.DeleteAndNextLabel == "Delete", "the only displayed item uses the Delete label");
                page.DeleteAndNextCommand.Execute(null);
                Pump(window);
                vm.ConfirmItemDeleteCommand.Execute(null);
                Pump(window);
                failures += Expect(!page.Editor.IsOpen, "deleting the last remaining displayed item closes the editor");
            }

            page.SearchText = string.Empty;
            Pump(window);
            var ids = CollectDisplayedItemIds(page);
            var lastId = ids[^1];
            var previousId = ids[^2];
            page.EditItemCommand.Execute(lastId);
            Pump(window);
            failures += Expect(page.DeleteAndNextLabel == "Delete", "last displayed item uses the Delete label");
            page.DeleteAndNextCommand.Execute(null);
            Pump(window);
            vm.ConfirmItemDeleteCommand.Execute(null);
            Pump(window);
            failures += Expect(!page.Editor.IsOpen, "deleting the last item closes the edit form");
            failures += Expect(FindItem(vm, previousId) is not null, "deleting the last item leaves the previous item in the list");
            failures += Expect(FindItem(vm, lastId) is null, "deleting the last item removes that item");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyNarrowLayoutAndValidation()
    {
        var failures = 0;
        var window = OpenLivingExpenses(1180, 800);
        try
        {
            var vm = RequireViewModel(window);
            var page = RequireCategory(vm);
            var ids = CollectDisplayedItemIds(page);
            page.EditItemCommand.Execute(ids[1]);
            Pump(window);
            page.Editor.AmountText = "not-a-number";
            page.Editor.TryValidate();
            Pump(window);

            var deleteButton = FindButton(window, "Delete and go to next");
            var previous = FindButton(window, "Previous item");
            var save = FindButtonByContent(window, "Save");
            failures += Expect(deleteButton is not null && previous is not null && save is not null, "narrow edit form still shows delete, previous, and save");
            if (deleteButton is not null && previous is not null && save is not null)
            {
                failures += Expect(deleteButton.Bounds.Width > 0 && deleteButton.Bounds.Height > 0, "delete and next stays visible at the minimum window width");
                failures += Expect(previous.Bounds.X >= deleteButton.Bounds.Right - 1, "delete and next stays left of Previous at the minimum window width");
                failures += Expect(save.Bounds.Right <= window.Bounds.Width + 1, "Save stays inside the narrow window");
            }

            failures += Expect(page.Editor.HasValidationMessage, "invalid amount still shows the validation message");
            failures += Expect(FindVisibleText(window, page.Editor.ValidationMessage), "validation message remains visible beside the action buttons");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static MainWindow OpenLivingExpenses(double width, double height)
    {
        var window = App.CreateMainWindow(SampleBudget.LivingExpensesId, checkForUpdatesOnStartup: false);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump(window);
        return window;
    }

    private static void Pump(MainWindow window)
    {
        for (var i = 0; i < 16; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        _ = window;
    }

    private static MainWindowViewModel RequireViewModel(MainWindow window)
        => window.DataContext as MainWindowViewModel
            ?? throw new InvalidOperationException("Main window view model missing.");

    private static CategoryDetailViewModel RequireCategory(MainWindowViewModel vm)
        => vm.CategoryPage ?? throw new InvalidOperationException("Category page missing.");

    private static CategoryDetailView RequireDetail(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is CategoryDetailView view)
            {
                return view;
            }
        }

        throw new InvalidOperationException("Category detail view missing.");
    }

    private static List<string> CollectDisplayedItemIds(CategoryDetailViewModel page)
    {
        var ids = new List<string>();
        if (page.VisibleLines.Count > 0)
        {
            for (var i = 0; i < page.VisibleLines.Count; i++)
            {
                ids.Add(page.VisibleLines[i].Id);
            }

            return ids;
        }

        for (var s = 0; s < page.VisibleSections.Count; s++)
        {
            var lines = page.VisibleSections[s].Lines;
            for (var i = 0; i < lines.Count; i++)
            {
                ids.Add(lines[i].Id);
            }
        }

        return ids;
    }

    private static int FindDisplayedIndexByName(CategoryDetailViewModel page, string name)
    {
        var index = 0;
        if (page.VisibleLines.Count > 0)
        {
            for (var i = 0; i < page.VisibleLines.Count; i++)
            {
                if (string.Equals(page.VisibleLines[i].Name, name, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        for (var s = 0; s < page.VisibleSections.Count; s++)
        {
            var lines = page.VisibleSections[s].Lines;
            for (var i = 0; i < lines.Count; i++)
            {
                if (string.Equals(lines[i].Name, name, StringComparison.Ordinal))
                {
                    return index;
                }

                index++;
            }
        }

        return -1;
    }

    private static BudgetItem? FindItem(MainWindowViewModel vm, string itemId)
        => vm.Snapshot.FindCategory(SampleBudget.LivingExpensesId)?.FindItem(itemId, out _);

    private static decimal? FindInputAmount(MainWindowViewModel vm, string itemId)
        => FindItem(vm, itemId)?.InputAmount;

    private static bool IsLineEditing(CategoryDetailViewModel page, string itemId)
    {
        if (page.VisibleLines.Count > 0)
        {
            for (var i = 0; i < page.VisibleLines.Count; i++)
            {
                if (page.VisibleLines[i].Id == itemId)
                {
                    return page.VisibleLines[i].IsEditing;
                }
            }
        }

        for (var s = 0; s < page.VisibleSections.Count; s++)
        {
            var lines = page.VisibleSections[s].Lines;
            for (var i = 0; i < lines.Count; i++)
            {
                if (lines[i].Id == itemId)
                {
                    return lines[i].IsEditing;
                }
            }
        }

        return false;
    }

    private static bool IsItemVisible(MainWindow window, string itemId)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Border border
                && border.Classes.Contains("item-row")
                && border.Tag is string id
                && id == itemId
                && border.IsEffectivelyVisible)
            {
                var point = border.TranslatePoint(new Point(0, 0), window);
                return point is { Y: > 160 and < 780 };
            }
        }

        return false;
    }

    private static bool IsAmountFocusedAndSelected(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is TextBox box && box.Watermark == "0.00" && box.IsFocused)
            {
                var length = box.Text?.Length ?? 0;
                return length > 0 && box.SelectionStart == 0 && box.SelectionEnd == length;
            }
        }

        return false;
    }

    private static Button? FindButton(MainWindow window, string automationName)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Button button
                && Avalonia.Automation.AutomationProperties.GetName(button) == automationName
                && button.IsEffectivelyVisible)
            {
                return button;
            }
        }

        return null;
    }

    private static Button? FindButtonByContent(MainWindow window, string content)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Button button
                && button.IsEffectivelyVisible
                && string.Equals(button.Content?.ToString(), content, StringComparison.Ordinal))
            {
                return button;
            }
        }

        return null;
    }

    private static bool FindVisibleText(MainWindow window, string text)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is TextBlock block
                && block.IsEffectivelyVisible
                && string.Equals(block.Text, text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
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
