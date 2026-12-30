using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.Sync;
using SLHomeBudgetManager.Sync.Drive;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Data;

internal static class EditSessionVerifier
{
    public static int Run()
    {
        var failures = 0;
        var tempDir = Path.Combine(Path.GetTempPath(), "SLHomeBudgetManager-edit-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();

        try
        {
            failures += VerifyScrollStaysPut();
            failures += VerifyPreviousNextNavigation();
            failures += VerifyEditedRowHighlight();
            failures += VerifyItemRowHoverHighlight();
            failures += VerifyOpenFormSurvivesBackgroundSync(tempDir);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL edit session verifier crashed: " + ex);
            failures++;
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch (IOException) { }
        }

        if (failures == 0)
        {
            Console.WriteLine("Edit session verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " edit session verification check(s) failed.");
        return 1;
    }

    private static int VerifyScrollStaysPut()
    {
        var failures = 0;
        var window = OpenLivingExpenses();
        try
        {
            var vm = RequireViewModel(window);
            var page = RequireCategory(vm);
            var detail = RequireDetail(window);
            detail.ScrollItemList(420);
            Pump(window);
            var anchor = FindAnchor(window);
            failures += Expect(Math.Abs(detail.ListScrollOffset - 420) < 1, "list starts at the requested scroll offset");
            failures += Expect(anchor.Name is not null, "a list item is visible before editing");

            var itemId = FindVisibleItemId(page, 18);
            failures += Expect(itemId is not null, "living expenses has a scrolled item to edit");
            if (itemId is null)
            {
                return failures;
            }

            page.EditItemCommand.Execute(itemId);
            Pump(window);
            var afterEdit = FindAnchor(window);
            failures += Expect(page.Editor.IsOpen && page.Editor.IsEditing, "edit panel opens from the scrolled list");
            failures += Expect(afterEdit.Name == anchor.Name, "opening edit keeps the same visible item in place");
            failures += Expect(Math.Abs(afterEdit.Y - anchor.Y) < 2, "opening edit keeps the visible item at the same screen position");

            page.Editor.AmountText = "12";
            page.Editor.SaveCommand.Execute(null);
            Pump(window);
            var afterSave = FindAnchor(window);
            failures += Expect(!page.Editor.IsOpen, "saving closes the edit panel");
            failures += Expect(afterSave.Name == anchor.Name, "saving keeps the same visible item in place");
            failures += Expect(Math.Abs(afterSave.Y - anchor.Y) < 2, "saving restores the original screen position");
            failures += Expect(Math.Abs(detail.ListScrollOffset - 420) < 2, "saving restores the original scroll offset");

            page.EditItemCommand.Execute(itemId);
            Pump(window);
            page.Editor.CancelCommand.Execute(null);
            Pump(window);
            var afterCancel = FindAnchor(window);
            failures += Expect(!page.Editor.IsOpen, "cancel closes the edit panel");
            failures += Expect(afterCancel.Name == anchor.Name, "cancelling keeps the same visible item in place");
            failures += Expect(Math.Abs(detail.ListScrollOffset - 420) < 2, "cancelling restores the original scroll offset");

            detail.ScrollItemList(180);
            Pump(window);
            failures += Expect(Math.Abs(detail.ListScrollOffset - 180) < 2, "normal scrolling still moves the list");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyPreviousNextNavigation()
    {
        var failures = 0;
        var window = OpenLivingExpenses();
        try
        {
            var vm = RequireViewModel(window);
            var page = RequireCategory(vm);
            var detail = RequireDetail(window);
            var ids = CollectDisplayedItemIds(page);
            failures += Expect(ids.Count >= 3, "living expenses has enough items for previous and next");
            if (ids.Count < 3)
            {
                return failures;
            }

            page.BeginAdd();
            Pump(window);
            failures += Expect(!page.ShowEditNavigation, "add-item panel hides previous and next");
            failures += Expect(FindButton(window, "Previous item") is null, "add-item panel does not show Previous");
            page.Editor.CancelCommand.Execute(null);
            Pump(window);

            page.EditItemCommand.Execute(ids[0]);
            Pump(window);
            failures += Expect(page.ShowEditNavigation, "edit-item panel shows previous and next");
            failures += Expect(!page.CanGoToPreviousItem, "previous is disabled on the first displayed item");
            failures += Expect(page.CanGoToNextItem, "next is enabled on the first displayed item");
            var previousButton = FindButton(window, "Previous item") ?? FindButtonByContent(window, "Previous");
            failures += Expect(previousButton is not null && !previousButton.IsEnabled, "previous button is disabled on the first item");

            var firstAmount = page.Editor.AmountText;
            page.NextItemCommand.Execute(null);
            Pump(window);
            failures += Expect(page.Editor.ItemId == ids[1], "next opens the following displayed item");
            failures += Expect(page.Editor.AmountText != firstAmount || ids[0] != ids[1], "next loads the next item details");
            failures += Expect(IsAmountFocusedAndSelected(window), "next focuses and selects the amount field");
            failures += Expect(!vm.HasUnsavedChanges, "moving to the next clean item does not mark the form dirty");

            page.Editor.AmountText = "not-a-number";
            page.NextItemCommand.Execute(null);
            Pump(window);
            failures += Expect(page.Editor.ItemId == ids[1], "invalid amount stays on the current item");
            failures += Expect(page.Editor.HasValidationMessage, "invalid amount shows the validation error");

            page.Editor.AmountText = "33";
            var secondName = page.Editor.Name;
            page.PreviousItemCommand.Execute(null);
            Pump(window);
            failures += Expect(page.Editor.ItemId == ids[0], "previous returns to the earlier displayed item");
            failures += Expect(FindInputAmount(vm, ids[1]) == 33m, "previous commits the dirty amount locally");
            failures += Expect(IsAmountFocusedAndSelected(window), "previous focuses and selects the amount field");

            page.NextItemCommand.Execute(null);
            Pump(window);
            failures += Expect(page.Editor.Name == secondName && page.Editor.AmountText == "33", "returning next shows the committed amount");

            page.EditItemCommand.Execute(ids[^1]);
            Pump(window);
            failures += Expect(!page.CanGoToNextItem, "next is disabled on the last displayed item");
            var nextButton = FindButton(window, "Next item") ?? FindButtonByContent(window, "Next");
            failures += Expect(nextButton is not null && !nextButton.IsEnabled, "next button is disabled on the last item");

            page.Editor.CancelCommand.Execute(null);
            Pump(window);
            page.SearchText = "Insurance";
            Pump(window);
            var filtered = CollectDisplayedItemIds(page);
            failures += Expect(filtered.Count >= 2, "filter leaves at least two insurance items");
            if (filtered.Count >= 2)
            {
                page.EditItemCommand.Execute(filtered[0]);
                Pump(window);
                page.NextItemCommand.Execute(null);
                Pump(window);
                failures += Expect(page.Editor.ItemId == filtered[1], "next follows the filtered display order");
                failures += Expect(!filtered.Contains(ids[0]) || page.Editor.ItemId != ids[0], "next stays inside the filtered list");
            }

            page.Editor.CancelCommand.Execute(null);
            page.SearchText = string.Empty;
            Pump(window);
            detail.ScrollItemList(0);
            Pump(window);
            var lastVisible = FindLastFullyVisibleItemId(window, page);
            if (lastVisible is not null)
            {
                page.EditItemCommand.Execute(lastVisible);
                Pump(window);
                var beforeNext = detail.ListScrollOffset;
                page.NextItemCommand.Execute(null);
                Pump(window);
                failures += Expect(detail.ListScrollOffset >= beforeNext, "next only scrolls forward when needed");
                failures += Expect(IsItemVisible(window, page.Editor.ItemId), "next brings an off-screen item into view");
            }
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyEditedRowHighlight()
    {
        var failures = 0;
        var window = OpenLivingExpenses();
        try
        {
            var vm = RequireViewModel(window);
            var page = RequireCategory(vm);
            var ids = CollectDisplayedItemIds(page);
            failures += Expect(ids.Count >= 3, "living expenses has items for the edit highlight");
            failures += Expect(FindEditingRowIds(window).Count == 0, "no row is highlighted before editing");

            var firstId = ids[1];
            var row = FindItemRow(window, firstId);
            var heightBefore = row?.Bounds.Height ?? 0;
            page.EditItemCommand.Execute(firstId);
            Pump(window);
            row = FindItemRow(window, firstId);
            failures += Expect(IsLineEditing(page, firstId), "editing marks the current item row");
            failures += Expect(FindEditingRowIds(window).Count == 1 && FindEditingRowIds(window)[0] == firstId, "only the edited row is highlighted");
            failures += Expect(row is not null && Math.Abs(row.Bounds.Height - heightBefore) < 0.5, "the edit highlight does not change row height");
            failures += Expect(RowHasEditFill(row), "the highlighted row uses the soft blue edit fill");
            failures += Expect(RowHasVisibleAccent(row), "the highlighted row shows a 4px left accent bar");
            failures += Expect(RowHasVisibleOutline(row), "the highlighted row shows a visible outline");
            failures += Expect(RowBackgroundIsReadable(row), "the highlighted row keeps readable dark text on a light fill");

            page.NextItemCommand.Execute(null);
            Pump(window);
            failures += Expect(page.Editor.ItemId == ids[2], "next moves to the following item");
            failures += Expect(!IsLineEditing(page, firstId) && IsLineEditing(page, ids[2]), "next moves the highlight to the new item");
            failures += Expect(FindEditingRowIds(window).Count == 1 && FindEditingRowIds(window)[0] == ids[2], "only the newly edited row stays highlighted");

            page.PreviousItemCommand.Execute(null);
            Pump(window);
            failures += Expect(IsLineEditing(page, firstId) && !IsLineEditing(page, ids[2]), "previous moves the highlight back");

            page.Editor.CancelCommand.Execute(null);
            Pump(window);
            failures += Expect(FindEditingRowIds(window).Count == 0, "cancelling clears the edit highlight");
            failures += Expect(!IsLineEditing(page, firstId), "cancelling clears the edited item flag");

            page.EditItemCommand.Execute(firstId);
            Pump(window);
            page.Editor.SaveCommand.Execute(null);
            Pump(window);
            failures += Expect(FindEditingRowIds(window).Count == 0, "saving clears the edit highlight");

            page.BeginAdd();
            Pump(window);
            failures += Expect(FindEditingRowIds(window).Count == 0, "add item does not highlight a list row");
            page.Editor.CancelCommand.Execute(null);
            Pump(window);
        }
        finally
        {
            window.Close();
        }

        var income = App.CreateMainWindow(SampleBudget.IncomeId, checkForUpdatesOnStartup: false);
        income.Width = 1440;
        income.Height = 700;
        income.Show();
        Pump(income);
        try
        {
            var page = RequireCategory(RequireViewModel(income));
            var ids = CollectDisplayedItemIds(page);
            failures += Expect(ids.Count >= 2, "income has items for the flat-list highlight");
            if (ids.Count >= 2)
            {
                page.EditItemCommand.Execute(ids[0]);
                Pump(income);
                failures += Expect(FindEditingRowIds(income).Count == 1 && FindEditingRowIds(income)[0] == ids[0], "flat income list highlights the edited row");
                page.NextItemCommand.Execute(null);
                Pump(income);
                failures += Expect(FindEditingRowIds(income).Count == 1 && FindEditingRowIds(income)[0] == ids[1], "flat income list moves the highlight with next");
                page.Editor.CancelCommand.Execute(null);
                Pump(income);
                failures += Expect(FindEditingRowIds(income).Count == 0, "flat income list clears the highlight on close");
            }
        }
        finally
        {
            income.Close();
        }

        return failures;
    }

    private static int VerifyItemRowHoverHighlight()
    {
        var failures = 0;
        var window = OpenLivingExpenses();
        try
        {
            var page = RequireCategory(RequireViewModel(window));
            var ids = CollectDisplayedItemIds(page);
            failures += Expect(ids.Count >= 2, "living expenses has rows for the hover highlight");
            if (ids.Count < 2)
            {
                return failures;
            }

            var row = FindItemRow(window, ids[0]);
            var neighbour = FindItemRow(window, ids[1]);
            var header = FindSubcategoryHeader(window);
            failures += Expect(row is not null && neighbour is not null, "hover test finds two item rows");
            if (row is null || neighbour is null)
            {
                return failures;
            }

            var heightBefore = row.Bounds.Height;
            var before = DescribeBackground(row);
            failures += Expect(IsTransparentOrCard(row), "item rows start without a hover fill");
            Hover(window, row);
            failures += Expect(row.IsPointerOver, "headless pointer hover activates the item row");
            failures += Expect(RowHasHoverFill(row), "hovering an item row changes the rendered background");
            failures += Expect(!RowHasHoverFill(neighbour), "hovering one row does not fill its neighbour");
            failures += Expect(Math.Abs(row.Bounds.Height - heightBefore) < 0.5, "the hover fill does not change row height");
            failures += Expect(before != DescribeBackground(row), "the rendered hover background differs from the idle background");

            if (header is not null)
            {
                var headerBefore = DescribeBackground(header);
                Hover(window, header);
                failures += Expect(DescribeBackground(header) == headerBefore, "hovering a subcategory header does not apply the item-row fill");
            }

            page.EditItemCommand.Execute(ids[0]);
            Pump(window);
            row = FindItemRow(window, ids[0]);
            failures += Expect(row is not null && RowHasEditFill(row), "the edited row keeps the edit fill before hover");
            if (row is not null)
            {
                Hover(window, row);
                failures += Expect(RowHasEditFill(row), "hovering the edited row keeps the edit highlight");
                failures += Expect(!RowHasHoverFill(row), "hover does not replace the edit highlight");
            }
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyOpenFormSurvivesBackgroundSync(string tempDir)
    {
        var failures = 0;
        var setup = CreateConnected(tempDir, "edit-sync");
        var vm = new MainWindowViewModel(setup.Archive, setup.LocalStore, checkForUpdatesOnStartup: false, setup.Coordinator);
        var window = new MainWindow { DataContext = vm, Width = 1440, Height = 700 };
        window.Show();
        PumpUntilIdle(window, 200);

        vm.ShowPage(SampleBudget.LivingExpensesId);
        Pump(window);
        var page = RequireCategory(vm);
        var detail = RequireDetail(window);
        detail.ScrollItemList(360);
        Pump(window);
        var itemId = FindVisibleItemId(page, 16);
        failures += Expect(itemId is not null, "connected living expenses has an item to edit");
        if (itemId is null)
        {
            window.Close();
            return failures;
        }

        var offsetBeforeEdit = detail.ListScrollOffset;
        page.EditItemCommand.Execute(itemId);
        Pump(window);
        failures += Expect(page.Editor.IsOpen && !page.Editor.IsDirty, "clean edit panel is open before background sync");
        failures += Expect(!vm.HasUnsavedChanges, "clean edit panel is not marked dirty");

        var remote = BudgetStore.ApplyDocument(BudgetStore.ToDocument(setup.Archive));
        var remoteItem = remote.ActiveSnapshot.FindCategory(SampleBudget.LivingExpensesId)!.CollectItems()[0];
        remoteItem.Update("Remote synced item", remoteItem.InputAmount, remoteItem.InputPeriod);
        setup.Transport.ReplaceJson(setup.FileId, BudgetBackup.Serialize(remote));

        vm.SyncNowAsync().GetAwaiter().GetResult();
        PumpUntilIdle(window, 300);
        page = RequireCategory(vm);
        failures += Expect(page.Editor.IsOpen && page.Editor.ItemId == itemId, "background sync leaves the clean edit panel open");
        failures += Expect(page.Editor.IsEditing, "background sync keeps the same edit session");

        page.Editor.CancelCommand.Execute(null);
        Pump(window);
        page = RequireCategory(vm);
        failures += Expect(!page.Editor.IsOpen, "closing the panel applies the deferred remote archive");
        failures += Expect(FindItemName(vm, "Remote synced item") is not null, "deferred remote edit appears after the panel closes");
        failures += Expect(Math.Abs(RequireDetail(window).ListScrollOffset - offsetBeforeEdit) < 8, "applying deferred remote changes keeps the list near its scroll position");

        page.BeginAdd();
        Pump(window);
        remote = BudgetStore.ApplyDocument(BudgetStore.ToDocument(vm.Archive));
        remote.ActiveSnapshot.FindCategory(SampleBudget.IncomeId)!.CollectItems()[0]
            .Update("Remote wage edit", 1234m, BudgetPeriod.Yearly);
        setup.Transport.ReplaceJson(setup.FileId, BudgetBackup.Serialize(remote));
        vm.SyncNowAsync().GetAwaiter().GetResult();
        PumpUntilIdle(window, 300);
        page = RequireCategory(vm);
        failures += Expect(page.Editor.IsOpen && !page.Editor.IsEditing, "background sync leaves the add-item panel open");
        page.Editor.CancelCommand.Execute(null);
        Pump(window);
        failures += Expect(FindItemName(vm, "Remote wage edit") is not null, "deferred remote wage edit appears after the add panel closes");

        page = RequireCategory(vm);
        var firstId = FindVisibleItemId(page, 0);
        var secondId = FindVisibleItemId(page, 1);
        if (firstId is not null && secondId is not null)
        {
            page.EditItemCommand.Execute(firstId);
            Pump(window);
            page.Editor.AmountText = "41";
            page.NextItemCommand.Execute(null);
            Pump(window);
            failures += Expect(page.Editor.IsOpen && page.Editor.ItemId == secondId, "next keeps the edit panel open after a local commit");
            vm.FlushPendingDriveSaveAsync().GetAwaiter().GetResult();
            PumpUntilIdle(window, 300);
            page = RequireCategory(vm);
            failures += Expect(page.Editor.IsOpen && page.Editor.ItemId == secondId, "debounced save-sync does not close the panel after next");
            page.Editor.AmountText = "42";
            page.Editor.SaveCommand.Execute(null);
            Pump(window);
            failures += Expect(!RequireCategory(vm).Editor.IsOpen, "save still closes the edit panel");
            failures += Expect(FindInputAmount(vm, firstId) == 41m, "next committed the first item locally");
            failures += Expect(FindInputAmount(vm, secondId) == 42m, "save committed the second item locally");
        }

        window.Close();
        return failures;
    }

    private static ConnectedSetup CreateConnected(string tempDir, string name)
    {
        var localStore = new BudgetStore(Path.Combine(tempDir, name + "-local.json"));
        var cacheStore = new BudgetStore(Path.Combine(tempDir, name + "-cache.json"));
        var archive = localStore.LoadOrSeed();
        cacheStore.Save(archive, stampLocalEdits: false);
        var transport = new InMemoryDriveTransport();
        var coordinator = new DriveSyncCoordinator(
            localStore,
            cacheStore,
            new DriveTokenStore(Path.Combine(tempDir, name + "-token.bin"), new LocalFileKeyTokenProtector(Path.Combine(tempDir, name + "-token.key"))),
            Path.Combine(tempDir, name + "-settings.json"));
        coordinator.AttachTransport(transport, "refresh-token", "scotty@example.com");
        coordinator.CreateSharedBudgetAsync(archive, CancellationToken.None).GetAwaiter().GetResult();
        return new ConnectedSetup(coordinator, localStore, transport, coordinator.FileId ?? string.Empty, archive);
    }

    private static MainWindow OpenLivingExpenses()
    {
        var window = App.CreateMainWindow(SampleBudget.LivingExpensesId, checkForUpdatesOnStartup: false);
        window.Width = 1440;
        window.Height = 700;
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

    private static void PumpUntilIdle(MainWindow window, int milliseconds)
    {
        var until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < until)
        {
            Pump(window);
            Thread.Sleep(20);
        }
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

    private static (string? Name, double Y) FindAnchor(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Border border && border.Classes.Contains("item-row") && border.IsEffectivelyVisible)
            {
                var point = border.TranslatePoint(new Point(0, 0), window);
                if (point is { Y: > 180 and < 520 })
                {
                    var name = border.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text;
                    return (name, point.Value.Y);
                }
            }
        }

        return (null, 0);
    }

    private static string? FindVisibleItemId(CategoryDetailViewModel page, int index)
    {
        var ids = CollectDisplayedItemIds(page);
        return index < ids.Count ? ids[index] : null;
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

    private static decimal? FindInputAmount(MainWindowViewModel vm, string itemId)
    {
        var category = vm.Archive.ActiveSnapshot.FindCategory(SampleBudget.LivingExpensesId);
        return category?.FindItem(itemId, out _)?.InputAmount;
    }

    private static string? FindItemName(MainWindowViewModel vm, string name)
    {
        var living = vm.Archive.ActiveSnapshot.FindCategory(SampleBudget.LivingExpensesId);
        var income = vm.Archive.ActiveSnapshot.FindCategory(SampleBudget.IncomeId);
        if (living is not null)
        {
            var items = living.CollectItems();
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Name == name)
                {
                    return items[i].Name;
                }
            }
        }

        if (income is not null)
        {
            var items = income.CollectItems();
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Name == name)
                {
                    return items[i].Name;
                }
            }
        }

        return null;
    }

    private static string? FindLastFullyVisibleItemId(MainWindow window, CategoryDetailViewModel page)
    {
        string? last = null;
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Border border
                && border.Classes.Contains("item-row")
                && border.Tag is string id
                && border.IsEffectivelyVisible)
            {
                var point = border.TranslatePoint(new Point(0, 0), window);
                if (point is { Y: > 180 and < 620 })
                {
                    last = id;
                }
            }
        }

        _ = page;
        return last;
    }

    private static bool IsItemVisible(MainWindow window, string? itemId)
    {
        if (itemId is null)
        {
            return false;
        }

        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Border border
                && border.Classes.Contains("item-row")
                && border.Tag is string id
                && id == itemId
                && border.IsEffectivelyVisible)
            {
                var point = border.TranslatePoint(new Point(0, 0), window);
                return point is { Y: > 160 and < 680 };
            }
        }

        return false;
    }

    private static bool IsAmountFocusedAndSelected(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is TextBox box
                && box.Watermark == "0.00"
                && box.IsFocused)
            {
                var length = box.Text?.Length ?? 0;
                return length > 0 && box.SelectionStart == 0 && box.SelectionEnd == length;
            }
        }

        return false;
    }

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

    private static List<string> FindEditingRowIds(MainWindow window)
    {
        var ids = new List<string>();
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Border border
                && border.Classes.Contains("item-row")
                && border.Classes.Contains("editing")
                && border.Tag is string id)
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    private static Border? FindItemRow(MainWindow window, string itemId)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Border border
                && border.Classes.Contains("item-row")
                && border.Tag is string id
                && id == itemId)
            {
                return border;
            }
        }

        return null;
    }

    private static void Hover(MainWindow window, Control target)
    {
        var origin = target.TranslatePoint(new Point(0, 0), window)
            ?? throw new InvalidOperationException("Could not map the hover target into window coordinates.");
        var point = new Point(
            origin.X + Math.Max(24, target.Bounds.Width * 0.35),
            origin.Y + (target.Bounds.Height / 2));
        window.MouseMove(point, RawInputModifiers.None);
        Pump(window);
        Thread.Sleep(80);
        Pump(window);
    }

    private static string DescribeBackground(Border row)
        => row.Background is ISolidColorBrush brush ? brush.Color.ToString() : row.Background?.GetType().Name ?? "null";

    private static bool IsTransparentOrCard(Border row)
    {
        if (row.Background is not ISolidColorBrush brush)
        {
            return row.Background is null;
        }

        return brush.Color.A == 0
            || (brush.Color.R == 0xFF && brush.Color.G == 0xFC && brush.Color.B == 0xF8);
    }

    private static bool RowHasHoverFill(Border? row)
        => row?.Background is ISolidColorBrush brush
            && brush.Color.A == 255
            && brush.Color.R == 0xF7
            && brush.Color.G == 0xF3
            && brush.Color.B == 0xEB;

    private static Border? FindSubcategoryHeader(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Border border
                && border.Classes.Contains("subcategory-header")
                && border.IsEffectivelyVisible
                && border.Bounds.Height > 0)
            {
                return border;
            }
        }

        return null;
    }

    private static bool RowHasEditFill(Border? row)
        => row?.Background is ISolidColorBrush brush
            && brush.Color.A == 255
            && brush.Color.R == 0xDC
            && brush.Color.G == 0xE8
            && brush.Color.B == 0xF7;

    private static bool RowHasVisibleAccent(Border? row)
    {
        if (row is null)
        {
            return false;
        }

        foreach (var visual in row.GetVisualDescendants())
        {
            if (visual is Border accent
                && accent.Classes.Contains("edit-accent")
                && accent.IsEffectivelyVisible
                && Math.Abs(accent.Bounds.Width - 4) < 0.5
                && accent.Background is ISolidColorBrush brush
                && brush.Color.A == 255)
            {
                return true;
            }
        }

        return false;
    }

    private static bool RowHasVisibleOutline(Border? row)
    {
        if (row is null)
        {
            return false;
        }

        foreach (var visual in row.GetVisualDescendants())
        {
            if (visual is Border outline
                && outline.Classes.Contains("edit-outline")
                && outline.IsEffectivelyVisible
                && outline.BorderThickness.Left >= 1
                && outline.BorderBrush is ISolidColorBrush brush
                && brush.Color.A == 255)
            {
                return true;
            }
        }

        return false;
    }

    private static bool RowBackgroundIsReadable(Border? row)
    {
        if (row?.Background is not ISolidColorBrush brush || brush.Color.A < 255)
        {
            return false;
        }

        var color = brush.Color;
        var luminance = (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;
        return luminance > 0.75;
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

    private sealed record ConnectedSetup(
        DriveSyncCoordinator Coordinator,
        BudgetStore LocalStore,
        InMemoryDriveTransport Transport,
        string FileId,
        BudgetArchive Archive);
}
