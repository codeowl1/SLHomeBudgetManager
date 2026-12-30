using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Data;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.Updates;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Screenshot;

internal static class ScreenshotRunner
{
    public static int Run(string[] args)
    {
        var outputDir = ReadOption(args, "--out") ?? Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(outputDir);

        if (HasFlag(args, "--delete-next-shots"))
        {
            AppBuilder.Configure<App>()
                .UseSkia()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                .WithInterFont()
                .SetupWithoutStarting();
            CaptureDeleteNextShots(outputDir);
            return 0;
        }

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            })
            .WithInterFont()
            .SetupWithoutStarting();

        Capture(outputDir, "dashboard", "dashboard.png", 1440, 980, ShowPreviewUpdate);
        Capture(outputDir, "dashboard", "dashboard_source_header_border.png", 1440, 980);
        Capture(outputDir, "dashboard", "remaining-positive.png", 1440, 980);
        Capture(outputDir, "dashboard", "remaining-negative.png", 1440, 980, MakeRemainingNegative);
        Capture(outputDir, "dashboard", "remaining-zero.png", 1440, 980, MakeRemainingZero);
        Capture(outputDir, "living-expenses", "living-expenses-detail.png", 1440, 1280);
        Capture(outputDir, "debt", "debt-detail.png", 1440, 900);
        Capture(outputDir, "income", "income-detail.png", 1440, 900);
        Capture(outputDir, "living-expenses", "add-item.png", 1440, 1280, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.CategoryPage?.BeginAdd();
                if (vm.CategoryPage is not null)
                {
                    vm.CategoryPage.Editor.Name = "Garden mulch";
                    vm.CategoryPage.Editor.AmountText = "180";
                }
            }
        });
        Capture(outputDir, "living-expenses", "add-item-focused.png", 1440, 1280, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.CategoryPage?.BeginAdd();
            }
        });
        Capture(outputDir, "living-expenses", "edit-item.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm && vm.CategoryPage is not null)
            {
                string? itemId = null;
                var seen = 0;
                for (var s = 0; s < vm.CategoryPage.VisibleSections.Count && itemId is null; s++)
                {
                    var lines = vm.CategoryPage.VisibleSections[s].Lines;
                    for (var i = 0; i < lines.Count; i++)
                    {
                        if (seen == 4)
                        {
                            itemId = lines[i].Id;
                            break;
                        }

                        seen++;
                    }
                }

                if (itemId is not null)
                {
                    vm.CategoryPage.EditItemCommand.Execute(itemId);
                }
            }
        });
        CaptureEditorOverScrolledList(outputDir, "editor-shadow-scrolled-list.png", 1440, 900);
        Capture(outputDir, "living-expenses", "manage-subcategories.png", 1440, 1280, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.CategoryPage?.BeginManageSubcategories();
            }
        });
        Capture(outputDir, "living-expenses", "manage_subcategories_add_open.png", 1440, 1280, window =>
        {
            if (window.DataContext is MainWindowViewModel vm && vm.CategoryPage is not null)
            {
                vm.CategoryPage.BeginManageSubcategories();
                vm.CategoryPage.Manager.ShowAddForm();
                vm.CategoryPage.Manager.NewName = "Pets";
            }
        });
        CaptureSubcategoryJump(outputDir, "supplements", "subcategory-jump-supplements.png", 1440, 900);
        Capture(outputDir, "dashboard", "sidebar-update-available.png", 1440, 980, ShowPreviewUpdate);
        Capture(outputDir, "dashboard", "sidebar-update-available-min.png", 1180, 760, ShowPreviewUpdate);
        CaptureSidebarUpdateHover(outputDir, "sidebar_update_hover.png", 1440, 980);
        Capture(outputDir, "dashboard", "sidebar-update-checking.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewChecking();
            }
        });
        Capture(outputDir, "dashboard", "sidebar-update-downloading.png", 1440, 980, window =>
        {
            ShowPreviewUpdate(window);
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewDownloading();
            }
        });
        Capture(outputDir, "dashboard", "release-notes-modal.png", 1440, 980, window =>
        {
            ShowPreviewUpdate(window);
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.OpenReleaseNotesCommand.Execute(null);
            }
        });
        Capture(outputDir, "dashboard", "start-fresh-modal.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.OpenStartFreshCommand.Execute(null);
            }
        });
        Capture(outputDir, "dashboard", "sidebar-settings.png", 1440, 980);
        Capture(outputDir, "dashboard", "sidebar-settings-disconnected.png", 1440, 980);
        Capture(outputDir, "dashboard", "sidebar-settings-min.png", 1180, 760);
        Capture(outputDir, "dashboard", "sidebar-settings-synced.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewDriveConnected("scotty@example.com", "Last synced 6:32 PM");
            }
        });
        Capture(outputDir, "dashboard", "sidebar-sync-now.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewDriveConnected("scotty@example.com", "Last synced 6:32 PM");
            }
        });
        Capture(outputDir, "dashboard", "settings-backup-tab.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.OpenSettingsCommand.Execute(null);
            }
        });
        Capture(outputDir, "dashboard", "settings-log-save-as-file.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewLog(
                    "2026-12-30 17:52:55.208 +11:00 INFO Drive sync: starting save."
                    + Environment.NewLine
                    + "2026-12-30 17:52:56.010 +11:00 INFO Drive sync: upload finished in 812 ms."
                    + Environment.NewLine
                    + "2026-12-30 17:52:56.040 +11:00 INFO Drive sync: finished save with status Synced.");
                vm.ReportLogSaved("SLHomeBudgetManager-log-2026-12-30-1757.txt");
            }
        });
        Capture(outputDir, "dashboard", "settings-log-tab.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewLog(
                    "2026-12-29 07:01:00.000 +00:00 INFO Update: starting install of SLHomeBudgetManager-Setup-0.1.23-win-x64.exe"
                    + Environment.NewLine
                    + "2026-12-29 07:01:01.120 +00:00 INFO Update: downloading installer."
                    + Environment.NewLine
                    + "2026-12-29 07:01:04.440 +00:00 INFO Update: verifying download."
                    + Environment.NewLine
                    + "2026-12-29 07:01:04.510 +00:00 ERROR Update: install failed."
                    + Environment.NewLine
                    + "System.InvalidOperationException: Call from invalid thread"
                    + Environment.NewLine
                    + "   at SLHomeBudgetManager.ViewModels.MainWindowViewModel.FlushPendingState()");
            }
        });
        Capture(outputDir, "dashboard", "settings-log-clear-confirm.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewLog("2026-12-29 07:01:00.000 +00:00 INFO Update: starting install.");
                vm.OpenClearLogCommand.Execute(null);
            }
        });
        Capture(outputDir, "dashboard", "settings-about-tab.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewAboutTab();
            }
        });
        Capture(outputDir, "dashboard", "settings-reset-tab.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewResetTab();
            }
        });
        Capture(outputDir, "dashboard", "settings-reset-sample-confirm.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewResetConfirm(BudgetResetKind.Sample);
            }
        });
        Capture(outputDir, "dashboard", "settings-reset-clear-items-confirm.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewResetConfirm(BudgetResetKind.ClearItems);
            }
        });
        Capture(outputDir, "dashboard", "settings-reset-clear-subcategories-confirm.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewResetConfirm(BudgetResetKind.ClearItemsAndUserSubcategories);
            }
        });
        Capture(outputDir, "dashboard", "settings-cloud-sync-disconnected.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewDriveDisconnected();
                vm.OpenSettingsCommand.Execute(null);
                vm.SelectCloudSyncTabCommand.Execute(null);
            }
        });
        Capture(outputDir, "dashboard", "settings-cloud-sync-unconfigured.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.OpenSettingsCommand.Execute(null);
                vm.SelectCloudSyncTabCommand.Execute(null);
            }
        });
        Capture(outputDir, "dashboard", "settings-cloud-sync-connected.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewDriveConnected("scotty@example.com", "Synced");
                vm.OpenSettingsCommand.Execute(null);
                vm.SelectCloudSyncTabCommand.Execute(null);
            }
        });
        Capture(outputDir, "dashboard", "drive-choose-dialog.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewDriveChoice();
            }
        });
        Capture(outputDir, "dashboard", "drive-interactive-wait.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.ShowPreviewDriveInteractiveWait();
            }
        });
        Capture(outputDir, "dashboard", "restore-backup-modal.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.OpenSettingsCommand.Execute(null);
                vm.ShowPreviewRestoreConfirm("SLHomeBudget-Backup-2026-12-28.json", 1, 48);
            }
        });
        Capture(outputDir, "living-expenses", "living_expenses_clean_default.png", 1440, 1280);
        CaptureLivingExpensesRowHover(outputDir, "living_expenses_row_hover.png", 1440, 1280);
        Capture(outputDir, "income", "income_subcategories_off.png", 1440, 900);
        Capture(outputDir, "income", "income_subcategories_on.png", 1440, 980, EnableIncomeSubcategories);
        Capture(outputDir, "living-expenses", "living_expenses_flattened.png", 1440, 1280, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.CategoryPage?.SetSubcategoriesEnabled(false);
            }
        });
        Capture(outputDir, "living-expenses", "dashboard_living_subcategories_off.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm)
            {
                vm.CategoryPage?.SetSubcategoriesEnabled(false);
                vm.ShowPage(MainWindowViewModel.DashboardPageId);
            }
        });
        CaptureHistory(outputDir, "history-overview.png", 1440, 1180, vm => vm.HistoryPage.ShowScope(HistoryViewModel.OverviewScopeId));
        CaptureHistory(outputDir, "history-overview-fixed.png", 1440, 1180, vm => vm.HistoryPage.ShowScope(HistoryViewModel.OverviewScopeId));
        CaptureHistory(outputDir, "sidebar-dividers.png", 1440, 980, vm => vm.ShowPage(MainWindowViewModel.DashboardPageId));
        CaptureHistoryMin(outputDir, "sidebar-dividers-min.png", 1180, 760);
        CaptureHistory(outputDir, "history-categories.png", 1440, 1280, vm => vm.HistoryPage.ShowScope(HistoryViewModel.CategoriesScopeId));
        CaptureHistory(outputDir, "history-subcategories.png", 1440, 1480, vm => vm.HistoryPage.ShowScope(HistoryViewModel.SubcategoriesScopeId, SampleBudget.LivingExpensesId));
        CaptureHistory(outputDir, "history-item.png", 1440, 1100, vm => vm.HistoryPage.ShowScope(HistoryViewModel.ItemScopeId, SampleBudget.LivingExpensesId, "House Insurance"));
        CaptureHistory(outputDir, "sidebar-year-switcher.png", 1440, 980, vm => vm.ShowPage(MainWindowViewModel.DashboardPageId));
        CaptureHistory(outputDir, "new-year-modal.png", 1440, 980, vm => vm.OpenNewYearCommand.Execute(null));
        Capture(outputDir, "history", "history-single-year.png", 1440, 980);
        CaptureHistory(outputDir, "sidebar-compact.png", 1440, 980, vm => vm.ShowPage(MainWindowViewModel.DashboardPageId));
        CaptureHistoryMin(outputDir, "sidebar-compact-min.png", 1180, 760);
        CaptureSidebarYearIconHover(outputDir, "sidebar-year-icon-hover.png", 1440, 980);
        Capture(outputDir, "living-expenses", "unsaved-changes-modal.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm && vm.CategoryPage is not null)
            {
                vm.CategoryPage.BeginAdd();
                vm.CategoryPage.Editor.Name = "Garden mulch";
                vm.CategoryPage.Editor.AmountText = "180";
                vm.ShowPage(MainWindowViewModel.DashboardPageId);
            }
        });
        Capture(outputDir, "living-expenses", "delete-item-modal.png", 1440, 980, window =>
        {
            if (window.DataContext is MainWindowViewModel vm && vm.CategoryPage is not null)
            {
                var itemId = FindFirstVisibleItemId(vm.CategoryPage);
                if (itemId is not null)
                {
                    vm.CategoryPage.RequestDeleteCommand.Execute(itemId);
                }
            }
        });
        Capture(outputDir, "living-expenses", "subcategory-add-shadow.png", 1440, 1280, window =>
        {
            if (window.DataContext is MainWindowViewModel vm && vm.CategoryPage is not null)
            {
                vm.CategoryPage.BeginManageSubcategories();
                vm.CategoryPage.Manager.ShowAddForm();
                vm.CategoryPage.Manager.NewName = "Pets";
            }
        });
        Capture(outputDir, "living-expenses", "add-item-shadow.png", 1440, 1280, window =>
        {
            if (window.DataContext is MainWindowViewModel vm && vm.CategoryPage is not null)
            {
                vm.CategoryPage.BeginAdd();
                vm.CategoryPage.Editor.Name = "Garden mulch";
                vm.CategoryPage.Editor.AmountText = "180";
            }
        });
        CaptureBulkAssignToolbar(outputDir, "bulk-assign-toolbar.png", 1440, 980);
        CaptureBulkAssignHint(outputDir, "bulk-assign-hint.png", 1440, 980);
        CaptureBulkAssignMockup(outputDir, "bulk-assign-mode.png", 1440, 980, selectMode: true, openAssignMenu: false);
        CaptureBulkAssignMockup(outputDir, "bulk-assign-toggle-disabled.png", 1440, 980, selectMode: true, openAssignMenu: false);
        CaptureBulkAssignMockup(outputDir, "bulk-assign-dropdown.png", 1440, 980, selectMode: true, openAssignMenu: true);
        return 0;
    }

    private static void CaptureBulkAssignToolbar(
        string outputDir,
        string fileName,
        double width,
        double height)
    {
        var window = App.CreateMainWindow(
            "living-expenses",
            checkForUpdatesOnStartup: false,
            bulkAssignPreview: true);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();
        Pump();

        CategoryDetailView? detailView = null;
        for (var attempt = 0; attempt < 8 && detailView is null; attempt++)
        {
            Pump();
            detailView = FindCategoryDetailView(window);
        }

        for (var attempt = 0; attempt < 8; attempt++)
        {
            Pump();
            if (detailView?.ScrollSubcategoryIntoView(BudgetCategory.UncategorizedId) == true)
            {
                break;
            }

            detailView ??= FindCategoryDetailView(window);
        }

        Pump();
        Pump();

        Button? bulkAssignButton = null;
        for (var attempt = 0; attempt < 8 && bulkAssignButton is null; attempt++)
        {
            Pump();
            bulkAssignButton = FindButtonByAutomationName(window, "Bulk assign");
        }

        if (bulkAssignButton is null)
        {
            throw new InvalidOperationException("Could not find the Bulk assign toolbar button to hover.");
        }

        var origin = bulkAssignButton.TranslatePoint(new Point(0, 0), window)
            ?? throw new InvalidOperationException("Could not map the Bulk assign button into window coordinates.");
        var hoverPoint = new Point(
            origin.X + (bulkAssignButton.Bounds.Width / 2),
            origin.Y + (bulkAssignButton.Bounds.Height / 2));
        window.MouseMove(hoverPoint, RawInputModifiers.None);
        Pump();
        Thread.Sleep(1200);
        Pump();
        Pump();

        if (!bulkAssignButton.IsPointerOver)
        {
            throw new InvalidOperationException("Headless pointer hover did not activate the Bulk assign button.");
        }

        ToolTip.SetIsOpen(bulkAssignButton, true);
        Pump();
        Pump();
        Thread.Sleep(200);
        Pump();

        SaveFrame(window, outputDir, fileName, "living-expenses");
        window.Close();
    }

    private static void CaptureBulkAssignHint(
        string outputDir,
        string fileName,
        double width,
        double height)
    {
        var window = App.CreateMainWindow(
            "living-expenses",
            checkForUpdatesOnStartup: false,
            bulkAssignPreview: true);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();
        Pump();

        if (window.DataContext is MainWindowViewModel vm && vm.CategoryPage is not null)
        {
            vm.CategoryPage.EnterSelectMode();
        }

        Pump();
        Thread.Sleep(280);
        Pump();
        Pump();

        SaveFrame(window, outputDir, fileName, "living-expenses");
        window.Close();
    }

    private static void CaptureBulkAssignMockup(
        string outputDir,
        string fileName,
        double width,
        double height,
        bool selectMode,
        bool openAssignMenu)
    {
        var window = App.CreateMainWindow(
            "living-expenses",
            checkForUpdatesOnStartup: false,
            bulkAssignPreview: true);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();
        Pump();

        if (window.DataContext is MainWindowViewModel vm && vm.CategoryPage is not null)
        {
            var page = vm.CategoryPage;
            if (selectMode)
            {
                page.EnterSelectMode();
                page.DismissBulkAssignHint();
                SelectFirstUncategorizedItems(page, 3);
                if (openAssignMenu)
                {
                    page.OpenAssignMenu();
                }
            }
        }

        Pump();
        Pump();

        CategoryDetailView? detailView = null;
        for (var attempt = 0; attempt < 8 && detailView is null; attempt++)
        {
            Pump();
            detailView = FindCategoryDetailView(window);
        }

        for (var attempt = 0; attempt < 8; attempt++)
        {
            Pump();
            if (detailView?.ScrollSubcategoryIntoView(BudgetCategory.UncategorizedId) == true)
            {
                break;
            }

            detailView ??= FindCategoryDetailView(window);
        }

        Pump();
        Pump();

        SaveFrame(window, outputDir, fileName, "living-expenses");
        window.Close();
    }

    private static void SelectFirstUncategorizedItems(CategoryDetailViewModel page, int count)
    {
        var section = page.FindVisibleSection(BudgetCategory.UncategorizedId);
        if (section is null)
        {
            return;
        }

        var limit = Math.Min(count, section.Lines.Count);
        for (var i = 0; i < limit; i++)
        {
            page.SetItemSelected(section.Lines[i].Id, selected: true);
        }
    }

    private static void CaptureHistory(
        string outputDir,
        string fileName,
        double width,
        double height,
        Action<MainWindowViewModel> afterShow)
    {
        var window = App.CreateMainWindow("history", checkForUpdatesOnStartup: false, historyPreview: true);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();
        if (window.DataContext is MainWindowViewModel vm)
        {
            afterShow(vm);
        }

        Pump();
        Pump();
        SaveFrame(window, outputDir, fileName, "history");
        window.Close();
    }

    private static void CaptureHistoryMin(string outputDir, string fileName, double width, double height)
    {
        var window = App.CreateMainWindow("dashboard", checkForUpdatesOnStartup: false, historyPreview: true);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();
        Pump();
        SaveFrame(window, outputDir, fileName, "dashboard");
        window.Close();
    }

    private static void EnableIncomeSubcategories(MainWindow window)
    {
        if (window.DataContext is not MainWindowViewModel vm || vm.CategoryPage is null)
        {
            return;
        }

        var page = vm.CategoryPage;
        page.SetSubcategoriesEnabled(true);
        page.BeginManageSubcategories();
        page.Manager.ShowAddForm();
        page.Manager.NewName = "Wages";
        page.Manager.AddCommand.Execute(null);
        page.Manager.ShowAddForm();
        page.Manager.NewName = "Investments";
        page.Manager.AddCommand.Execute(null);
        page.Manager.Close();

        AssignVisibleIncomeItem(page, "John Doe Wage", "wages");
        AssignVisibleIncomeItem(page, "Jane Doe Wage", "wages");
        page.BeginAdd();
        page.Editor.Name = "Index Fund";
        page.Editor.AmountText = "2400";
        SelectEditorSubcategory(page, "investments");
        page.Editor.SaveCommand.Execute(null);
    }

    private static void AssignVisibleIncomeItem(CategoryDetailViewModel page, string itemName, string subcategoryId)
    {
        string? itemId = null;
        for (var s = 0; s < page.VisibleSections.Count && itemId is null; s++)
        {
            var lines = page.VisibleSections[s].Lines;
            for (var i = 0; i < lines.Count; i++)
            {
                if (string.Equals(lines[i].Name, itemName, StringComparison.Ordinal))
                {
                    itemId = lines[i].Id;
                    break;
                }
            }
        }

        if (itemId is null)
        {
            for (var i = 0; i < page.VisibleLines.Count; i++)
            {
                if (string.Equals(page.VisibleLines[i].Name, itemName, StringComparison.Ordinal))
                {
                    itemId = page.VisibleLines[i].Id;
                    break;
                }
            }
        }

        if (itemId is null)
        {
            return;
        }

        page.EditItemCommand.Execute(itemId);
        SelectEditorSubcategory(page, subcategoryId);
        page.Editor.SaveCommand.Execute(null);
    }

    private static void SelectEditorSubcategory(CategoryDetailViewModel page, string subcategoryId)
    {
        for (var i = 0; i < page.Editor.Subcategories.Count; i++)
        {
            if (string.Equals(page.Editor.Subcategories[i].Id, subcategoryId, StringComparison.Ordinal))
            {
                page.Editor.SelectedSubcategory = page.Editor.Subcategories[i];
                return;
            }
        }
    }

    private static void MakeRemainingNegative(MainWindow window)
    {
        if (window.DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.ShowPage(SampleBudget.DebtId);
        if (vm.CategoryPage is null)
        {
            return;
        }

        string? mortgageId = null;
        for (var i = 0; i < vm.CategoryPage.VisibleLines.Count; i++)
        {
            if (string.Equals(vm.CategoryPage.VisibleLines[i].Name, "Mortgage", StringComparison.Ordinal))
            {
                mortgageId = vm.CategoryPage.VisibleLines[i].Id;
                break;
            }
        }

        if (mortgageId is null)
        {
            return;
        }

        vm.CategoryPage.EditItemCommand.Execute(mortgageId);
        vm.CategoryPage.Editor.AmountText = "62000";
        vm.CategoryPage.Editor.SaveCommand.Execute(null);
        vm.ShowPage(MainWindowViewModel.DashboardPageId);
    }

    private static void MakeRemainingZero(MainWindow window)
    {
        if (window.DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.OpenStartFreshCommand.Execute(null);
        vm.ZeroAllAmountsCommand.Execute(null);
    }

    private static void ShowPreviewUpdate(MainWindow window)
    {
        if (window.DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.ShowPreviewUpdate(
            new GitHubRelease
            {
                TagName = "v0.1.8",
                Name = "v0.1.8",
                HtmlUrl = "https://github.com/codeowl1/SLHomeBudgetManager/releases/tag/v0.1.8",
                PublishedAt = "2026-12-28T04:59:30Z",
                Assets =
                [
                    new GitHubReleaseAsset
                    {
                        Name = "SLHomeBudgetManager-Setup-0.1.8-win-x64.exe",
                        BrowserDownloadUrl = "https://github.com/codeowl1/SLHomeBudgetManager/releases/download/v0.1.8/SLHomeBudgetManager-Setup-0.1.8-win-x64.exe"
                    },
                    new GitHubReleaseAsset
                    {
                        Name = "SHA256SUMS.txt",
                        BrowserDownloadUrl = "https://github.com/codeowl1/SLHomeBudgetManager/releases/download/v0.1.8/SHA256SUMS.txt"
                    }
                ],
                Body = """
                    ## What's Changed
                    * Soften dashboard totals, scope period switcher, and add editable budget items
                    * Keep update checks in the sidebar so status stays next to Check for updates
                    * Show GitHub release notes in a scrollable overlay

                    **Full Changelog**: https://github.com/codeowl1/SLHomeBudgetManager/compare/v0.1.6...v0.1.8
                    """
            },
            "v0.1.8");
    }

    private static void Capture(
        string outputDir,
        string pageId,
        string fileName,
        double width,
        double height,
        Action<MainWindow>? afterShow = null)
    {
        var window = App.CreateMainWindow(pageId, checkForUpdatesOnStartup: false);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();

        Pump();
        afterShow?.Invoke(window);
        Pump();

        SaveFrame(window, outputDir, fileName, pageId);
        window.Close();
    }

    private static void CaptureSidebarUpdateHover(
        string outputDir,
        string fileName,
        double width,
        double height)
    {
        var window = App.CreateMainWindow("dashboard", checkForUpdatesOnStartup: false);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();
        ShowPreviewUpdate(window);
        Pump();
        Pump();

        Button? downloadButton = null;
        for (var attempt = 0; attempt < 8 && downloadButton is null; attempt++)
        {
            Pump();
            downloadButton = FindButtonByContent(window, "Download & Install");
        }

        if (downloadButton is null)
        {
            throw new InvalidOperationException("Could not find the Download & Install button to hover.");
        }

        var origin = downloadButton.TranslatePoint(new Point(0, 0), window)
            ?? throw new InvalidOperationException("Could not map the Download & Install button into window coordinates.");
        var hoverPoint = new Point(
            origin.X + (downloadButton.Bounds.Width / 2),
            origin.Y + (downloadButton.Bounds.Height / 2));
        window.MouseMove(hoverPoint, RawInputModifiers.None);
        Pump();
        Thread.Sleep(180);
        Pump();
        Pump();

        if (!downloadButton.IsPointerOver)
        {
            throw new InvalidOperationException("Headless pointer hover did not activate Download & Install.");
        }

        SaveFrame(window, outputDir, fileName, "sidebar-update-hover");
        window.Close();
    }

    private static void CaptureSidebarYearIconHover(
        string outputDir,
        string fileName,
        double width,
        double height)
    {
        var window = App.CreateMainWindow("dashboard", checkForUpdatesOnStartup: false, historyPreview: true);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();
        Pump();

        Button? newYearButton = null;
        for (var attempt = 0; attempt < 8 && newYearButton is null; attempt++)
        {
            Pump();
            newYearButton = FindButtonByAutomationName(window, "New year");
        }

        if (newYearButton is null)
        {
            throw new InvalidOperationException("Could not find the New year icon button to hover.");
        }

        var origin = newYearButton.TranslatePoint(new Point(0, 0), window)
            ?? throw new InvalidOperationException("Could not map the New year button into window coordinates.");
        var hoverPoint = new Point(
            origin.X + (newYearButton.Bounds.Width / 2),
            origin.Y + (newYearButton.Bounds.Height / 2));
        window.MouseMove(hoverPoint, RawInputModifiers.None);
        Pump();
        Thread.Sleep(180);
        Pump();
        Pump();

        if (!newYearButton.IsPointerOver)
        {
            throw new InvalidOperationException("Headless pointer hover did not activate the New year icon.");
        }

        SaveFrame(window, outputDir, fileName, "sidebar-year-icon-hover");
        window.Close();
    }

    private static Button? FindButtonByAutomationName(MainWindow window, string name)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Button button
                && string.Equals(Avalonia.Automation.AutomationProperties.GetName(button), name, StringComparison.Ordinal)
                && button.Bounds.Height > 0)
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
                && button.Content is string text
                && string.Equals(text, content, StringComparison.Ordinal)
                && button.Bounds.Height > 0)
            {
                return button;
            }
        }

        return null;
    }

    private static void CaptureLivingExpensesRowHover(
        string outputDir,
        string fileName,
        double width,
        double height)
    {
        var window = App.CreateMainWindow("living-expenses", checkForUpdatesOnStartup: false);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();
        Pump();

        Border? row = null;
        for (var attempt = 0; attempt < 8 && row is null; attempt++)
        {
            Pump();
            row = FindFirstItemRow(window);
        }

        if (row is null)
        {
            throw new InvalidOperationException("Could not find a Living Expenses item row to hover.");
        }

        var origin = row.TranslatePoint(new Point(0, 0), window)
            ?? throw new InvalidOperationException("Could not map the hovered item row into window coordinates.");
        var hoverPoint = new Point(
            origin.X + Math.Max(24, row.Bounds.Width * 0.35),
            origin.Y + (row.Bounds.Height / 2));
        window.MouseMove(hoverPoint, RawInputModifiers.None);
        Pump();
        Thread.Sleep(180);
        Pump();
        Pump();

        if (!row.IsPointerOver)
        {
            throw new InvalidOperationException("Headless pointer hover did not activate the item row.");
        }

        SaveFrame(window, outputDir, fileName, "living-expenses");
        window.Close();
    }

    private static Border? FindFirstItemRow(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Border border && border.Classes.Contains("item-row") && border.Bounds.Height > 0)
            {
                return border;
            }
        }

        return null;
    }

    private static void CaptureEditorOverScrolledList(
        string outputDir,
        string fileName,
        double width,
        double height)
    {
        var window = App.CreateMainWindow("living-expenses", checkForUpdatesOnStartup: false);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();
        Pump();

        CategoryDetailView? detailView = null;
        for (var attempt = 0; attempt < 8 && detailView is null; attempt++)
        {
            Pump();
            detailView = FindCategoryDetailView(window);
        }

        detailView?.ScrollItemList(220);
        Pump();

        if (window.DataContext is MainWindowViewModel vm && vm.CategoryPage is not null)
        {
            var itemId = FindFirstVisibleItemId(vm.CategoryPage);
            if (itemId is not null)
            {
                vm.CategoryPage.EditItemCommand.Execute(itemId);
            }
            else
            {
                vm.CategoryPage.BeginAdd();
                vm.CategoryPage.Editor.Name = "Garden mulch";
                vm.CategoryPage.Editor.AmountText = "180";
            }
        }

        Pump();
        detailView?.ScrollItemList(220);
        Pump();
        Pump();

        SaveFrame(window, outputDir, fileName, "living-expenses");
        window.Close();
    }

    private static string? FindFirstVisibleItemId(CategoryDetailViewModel page)
    {
        if (page.VisibleLines.Count > 0)
        {
            return page.VisibleLines[0].Id;
        }

        for (var i = 0; i < page.VisibleSections.Count; i++)
        {
            var lines = page.VisibleSections[i].Lines;
            if (lines.Count > 0)
            {
                return lines[0].Id;
            }
        }

        return null;
    }

    private static void CaptureSubcategoryJump(
        string outputDir,
        string subcategoryId,
        string fileName,
        double width,
        double height)
    {
        var window = App.CreateMainWindow("dashboard", checkForUpdatesOnStartup: false);
        window.Width = width;
        window.Height = height;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();

        if (window.DataContext is MainWindowViewModel vm)
        {
            vm.OpenSubcategoryCommand.Execute(subcategoryId);
        }

        Pump();
        Pump();

        CategoryDetailView? detailView = null;
        for (var attempt = 0; attempt < 8 && detailView is null; attempt++)
        {
            Pump();
            detailView = FindCategoryDetailView(window);
        }

        detailView?.FocusSubcategoryHeader(holdHighlight: true);
        if (window.DataContext is MainWindowViewModel focused && focused.CategoryPage is not null)
        {
            focused.CategoryPage.SetPulseHighlight(subcategoryId, highlighted: true);
        }

        Pump();
        detailView?.FocusSubcategoryHeader(holdHighlight: true);
        if (window.DataContext is MainWindowViewModel highlightedVm && highlightedVm.CategoryPage is not null)
        {
            highlightedVm.CategoryPage.SetPulseHighlight(subcategoryId, highlighted: true);
        }

        Pump();

        SaveFrame(window, outputDir, fileName, subcategoryId);
        window.Close();
    }

    private static CategoryDetailView? FindCategoryDetailView(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is CategoryDetailView detailView)
            {
                return detailView;
            }
        }

        return null;
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static void SaveFrame(MainWindow window, string outputDir, string fileName, string pageId)
    {
        var frame = window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("Headless renderer produced no frame for " + pageId);

        var path = Path.Combine(outputDir, fileName);
        frame.Save(path);
        Console.WriteLine("Wrote " + path);
    }

    private static void CaptureDeleteNextShots(string outputDir)
    {
        CaptureDeleteNextShot(outputDir, "delete_next_form.png", confirm: false);
        CaptureDeleteNextShot(outputDir, "delete_next_confirm.png", confirm: true);
    }

    private static void CaptureDeleteNextShot(string outputDir, string fileName, bool confirm)
    {
        var window = App.CreateMainWindow("living-expenses", checkForUpdatesOnStartup: false);
        window.Width = 1440;
        window.Height = 980;
        window.WindowState = WindowState.Normal;
        window.Show();
        Pump();
        Pump();

        if (window.DataContext is MainWindowViewModel vm && vm.CategoryPage is not null)
        {
            var gasId = FindItemIdByName(vm.CategoryPage, "Gas");
            if (gasId is not null)
            {
                vm.CategoryPage.EditItemCommand.Execute(gasId);
                Pump();
                if (confirm)
                {
                    vm.CategoryPage.DeleteAndNextCommand.Execute(null);
                }
            }
        }

        Pump();
        Pump();
        SaveFrame(window, outputDir, fileName, "living-expenses");
        window.Close();
    }

    private static string? FindItemIdByName(CategoryDetailViewModel page, string name)
    {
        for (var s = 0; s < page.VisibleSections.Count; s++)
        {
            var lines = page.VisibleSections[s].Lines;
            for (var i = 0; i < lines.Count; i++)
            {
                if (string.Equals(lines[i].Name, name, StringComparison.Ordinal))
                {
                    return lines[i].Id;
                }
            }
        }

        return null;
    }

    private static bool HasFlag(string[] args, string flag)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string? ReadOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.Ordinal))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
