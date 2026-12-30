using System.ComponentModel;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Data;
using SLHomeBudgetManager.ViewModels;

namespace SLHomeBudgetManager.Views;

public partial class MainWindow : Window
{
    private MainWindowViewModel? _viewModel;
    private DispatcherTimer? _bulkAssignHintTimer;
    private DispatcherTimer? _bulkAssignHintHideTimer;
    private bool _bulkAssignHintHeld;
    private int _newYearFocusAttempts;
    private bool _newYearFocusCompleted;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnWindowPointerPressed, RoutingStrategies.Tunnel);
        KeyDown += OnWindowKeyDown;
        DataContextChanged += OnDataContextChanged;
        Closing += OnWindowClosing;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.ExportBackupRequested -= OnExportBackupRequested;
            _viewModel.LoadBackupRequested -= OnLoadBackupRequested;
            _viewModel.CopyLogRequested -= OnCopyLogRequested;
            _viewModel.SaveLogRequested -= OnSaveLogRequested;
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.CloseWindowRequested -= OnCloseWindowRequested;
        }

        _viewModel = DataContext as MainWindowViewModel;
        if (_viewModel is not null)
        {
            _viewModel.ExportBackupRequested += OnExportBackupRequested;
            _viewModel.LoadBackupRequested += OnLoadBackupRequested;
            _viewModel.CopyLogRequested += OnCopyLogRequested;
            _viewModel.SaveLogRequested += OnSaveLogRequested;
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.CloseWindowRequested += OnCloseWindowRequested;
        }

        SyncBulkAssignHintOverlay();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.IsBulkAssignHintVisible)
            or nameof(MainWindowViewModel.CategoryPage))
        {
            SyncBulkAssignHintOverlay();
        }

        if (e.PropertyName is nameof(MainWindowViewModel.IsNewYearVisible)
            && _viewModel?.IsNewYearVisible == true)
        {
            ScheduleNewYearFocus();
        }

        if (e.PropertyName is nameof(MainWindowViewModel.IsUnsavedChangesVisible)
            && _viewModel?.IsUnsavedChangesVisible == false)
        {
            RestoreOpenFormFocus();
        }
    }

    private void ScheduleNewYearFocus()
    {
        _newYearFocusCompleted = false;
        _newYearFocusAttempts = 0;
        Dispatcher.UIThread.Post(TryFocusNewYear, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(TryFocusNewYear, DispatcherPriority.Background);
    }

    private void TryFocusNewYear()
    {
        if (_newYearFocusCompleted || _viewModel?.IsNewYearVisible != true)
        {
            return;
        }

        if (InputFocus.TryFocus(NewYearBox, selectAll: true))
        {
            _newYearFocusCompleted = true;
            return;
        }

        _newYearFocusAttempts++;
        if (_newYearFocusAttempts < 8)
        {
            Dispatcher.UIThread.Post(TryFocusNewYear, DispatcherPriority.Background);
        }
    }

    private void RestoreOpenFormFocus()
    {
        if (_viewModel?.IsNewYearVisible == true)
        {
            ScheduleNewYearFocus();
            return;
        }

        foreach (var visual in this.GetVisualDescendants())
        {
            if (visual is CategoryDetailView detailView)
            {
                detailView.ApplyAutofocus();
                return;
            }
        }
    }

    private void SyncBulkAssignHintOverlay()
    {
        if (_viewModel?.IsBulkAssignHintVisible == true)
        {
            ShowBulkAssignHintOverlay();
            return;
        }

        HideBulkAssignHintOverlay();
    }

    private void ShowBulkAssignHintOverlay()
    {
        StopBulkAssignHintHideTimer();
        BulkAssignHintOverlay.IsVisible = true;
        BulkAssignHintOverlay.IsHitTestVisible = true;
        BulkAssignHintOverlay.Opacity = 0;
        Dispatcher.UIThread.Post(() =>
        {
            if (_viewModel?.IsBulkAssignHintVisible == true)
            {
                BulkAssignHintOverlay.Opacity = 1;
            }
        }, DispatcherPriority.Background);

        if (BulkAssignHintCard.IsPointerOver)
        {
            HoldBulkAssignHint();
            return;
        }

        _bulkAssignHintHeld = false;
        StartBulkAssignHintTimer();
    }

    private void HideBulkAssignHintOverlay()
    {
        StopBulkAssignHintTimer();
        _bulkAssignHintHeld = false;
        if (!BulkAssignHintOverlay.IsVisible)
        {
            BulkAssignHintOverlay.IsHitTestVisible = false;
            BulkAssignHintOverlay.Opacity = 0;
            return;
        }

        BulkAssignHintOverlay.IsHitTestVisible = false;
        BulkAssignHintOverlay.Opacity = 0;
        StopBulkAssignHintHideTimer();
        _bulkAssignHintHideTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(240)
        };
        _bulkAssignHintHideTimer.Tick += OnBulkAssignHintHideTick;
        _bulkAssignHintHideTimer.Start();
    }

    private void OnBulkAssignHintTimerTick(object? sender, EventArgs e)
    {
        StopBulkAssignHintTimer();
        if (_bulkAssignHintHeld || BulkAssignHintCard.IsPointerOver)
        {
            HoldBulkAssignHint();
            return;
        }

        _viewModel?.CategoryPage?.DismissBulkAssignHint();
    }

    private void OnBulkAssignHintHideTick(object? sender, EventArgs e)
    {
        StopBulkAssignHintHideTimer();
        if (_viewModel?.IsBulkAssignHintVisible == true)
        {
            return;
        }

        BulkAssignHintOverlay.IsVisible = false;
        BulkAssignHintOverlay.IsHitTestVisible = false;
    }

    private void StopBulkAssignHintTimer()
    {
        if (_bulkAssignHintTimer is null)
        {
            return;
        }

        _bulkAssignHintTimer.Tick -= OnBulkAssignHintTimerTick;
        _bulkAssignHintTimer.Stop();
        _bulkAssignHintTimer = null;
    }

    private void StopBulkAssignHintHideTimer()
    {
        if (_bulkAssignHintHideTimer is null)
        {
            return;
        }

        _bulkAssignHintHideTimer.Tick -= OnBulkAssignHintHideTick;
        _bulkAssignHintHideTimer.Stop();
        _bulkAssignHintHideTimer = null;
    }

    private void OnBulkAssignHintPointerEntered(object? sender, PointerEventArgs e)
    {
        HoldBulkAssignHint();
    }

    private void OnBulkAssignHintPointerExited(object? sender, PointerEventArgs e)
    {
        if (_viewModel?.IsBulkAssignHintVisible != true)
        {
            _bulkAssignHintHeld = false;
            return;
        }

        _bulkAssignHintHeld = false;
        StartBulkAssignHintTimer();
    }

    private void OnBulkAssignHintPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsFromDontShowBulkAssignHintAgain(e.Source))
        {
            return;
        }

        _viewModel?.CategoryPage?.DismissBulkAssignHint();
        e.Handled = true;
    }

    private bool IsFromDontShowBulkAssignHintAgain(object? source)
    {
        for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (ReferenceEquals(visual, DontShowBulkAssignHintAgainButton))
            {
                return true;
            }
        }

        return false;
    }

    private void HoldBulkAssignHint()
    {
        _bulkAssignHintHeld = true;
        StopBulkAssignHintTimer();
        if (_viewModel?.IsBulkAssignHintVisible == true)
        {
            BulkAssignHintOverlay.Opacity = 1;
        }
    }

    private void StartBulkAssignHintTimer()
    {
        StopBulkAssignHintTimer();
        _bulkAssignHintTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(2500)
        };
        _bulkAssignHintTimer.Tick += OnBulkAssignHintTimerTick;
        _bulkAssignHintTimer.Start();
    }

    private void OnWindowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_viewModel?.CategoryPage?.IsAssignMenuOpen != true)
        {
            return;
        }

        if (IsInsideAssignMenuOrTrigger(e.Source))
        {
            return;
        }

        _viewModel.CategoryPage.CloseAssignMenu();
        e.Handled = true;
    }

    private static bool IsInsideAssignMenuOrTrigger(object? source)
    {
        for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is Border border && border.Classes.Contains("assign-menu"))
            {
                return true;
            }

            if (visual is Button button
                && string.Equals(AutomationProperties.GetName(button), "Assign to", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (e.Key == Key.Enter && (IsDeleteConfirmOpen(vm) || vm.IsUnsavedChangesVisible))
        {
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Escape)
        {
            return;
        }

        if (vm.IsUnsavedChangesVisible)
        {
            vm.KeepEditingCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.IsItemDeleteConfirmVisible)
        {
            vm.CancelItemDeleteCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.CategoryPage?.HandleEscape() == true)
        {
            e.Handled = true;
            return;
        }

        if (vm.IsSubcategoryDeleteConfirmVisible)
        {
            vm.CancelSubcategoryDeleteCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.IsNewYearVisible)
        {
            vm.CloseNewYearCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.IsDeleteYearVisible)
        {
            vm.CloseDeleteYearCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.IsResetConfirmVisible)
        {
            vm.CancelResetCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.IsClearLogConfirmVisible)
        {
            vm.CancelClearLogCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.IsRestoreConfirmVisible)
        {
            vm.CancelLoadBackupCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.IsStartFreshVisible)
        {
            vm.CloseStartFreshCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.IsShareVisible)
        {
            vm.CloseShareCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.IsDriveChoiceVisible)
        {
            vm.CloseDriveChoiceCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.IsSettingsVisible)
        {
            vm.CloseSettingsCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (vm.IsReleaseNotesVisible)
        {
            vm.CloseReleaseNotesCommand.Execute(null);
            e.Handled = true;
        }
    }

    private bool _allowClose;

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose || DataContext is not MainWindowViewModel vm || !vm.HasUnsavedChanges)
        {
            return;
        }

        e.Cancel = true;
        vm.RequestWindowClose();
    }

    private void OnCloseWindowRequested(object? sender, EventArgs e)
    {
        _allowClose = true;
        Close();
    }

    private static bool IsDeleteConfirmOpen(MainWindowViewModel vm)
        => vm.IsItemDeleteConfirmVisible
            || vm.IsSubcategoryDeleteConfirmVisible
            || vm.IsDeleteYearVisible;

    private void OnNewYearBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CloseNewYearCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnNewYearModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnDeleteYearBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CloseDeleteYearCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnDeleteYearModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private async void OnExportBackupRequested(object? sender, EventArgs e)
    {
        await ExportBackupAsync();
    }

    private async void OnLoadBackupRequested(object? sender, EventArgs e)
    {
        await LoadBackupAsync();
    }

    internal async Task ExportBackupAsync()
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.BeginBackupOperation();
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save backup",
                SuggestedFileName = BudgetBackup.SuggestedFileName(),
                DefaultExtension = "json",
                FileTypeChoices =
                [
                    new FilePickerFileType("JSON backup")
                    {
                        Patterns = ["*.json"],
                        MimeTypes = ["application/json"]
                    }
                ]
            });

            if (file is null)
            {
                return;
            }

            var json = vm.CreateBackupJson();
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek)
            {
                stream.SetLength(0);
            }

            await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true);
            await writer.WriteAsync(json);
            await writer.FlushAsync();
            vm.ReportBackupSaved(file.Name);
        }
        catch (Exception)
        {
            vm.ReportBackupError("Could not save the backup file.");
        }
        finally
        {
            vm.EndBackupOperation();
        }
    }

    internal async Task LoadBackupAsync()
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.BeginBackupOperation();
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Load backup",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("JSON backup")
                    {
                        Patterns = ["*.json"],
                        MimeTypes = ["application/json"]
                    }
                ]
            });

            if (files.Count == 0)
            {
                return;
            }

            var file = files[0];
            string json;
            try
            {
                await using var stream = await file.OpenReadAsync();
                using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                json = await reader.ReadToEndAsync();
            }
            catch (Exception)
            {
                vm.ReportBackupError("Could not read the backup file.");
                return;
            }

            vm.TryPrepareBackupRestoreFromJson(json, file.Name, out _);
        }
        catch (Exception)
        {
            vm.ReportBackupError("Could not read the backup file.");
        }
        finally
        {
            vm.EndBackupOperation();
        }
    }

    private void OnStartFreshBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CloseStartFreshCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnStartFreshModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnRestoreConfirmBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CancelLoadBackupCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnRestoreConfirmModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnItemDeleteBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CancelItemDeleteCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnItemDeleteModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnSubcategoryDeleteBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CancelSubcategoryDeleteCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnSubcategoryDeleteModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnReleaseNotesBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CloseReleaseNotesCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnReleaseNotesModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnUnsavedChangesBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.KeepEditingCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnUnsavedChangesModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private async void OnCopyLogRequested(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var clipboard = Clipboard;
        if (clipboard is null)
        {
            return;
        }

        var text = vm.LogText == "No log entries yet." ? string.Empty : vm.LogText;
        await clipboard.SetTextAsync(text);
    }

    private async void OnSaveLogRequested(object? sender, EventArgs e)
    {
        await SaveLogAsync();
    }

    internal async Task SaveLogAsync()
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save log",
                SuggestedFileName = AppLog.SuggestedSaveFileName(),
                DefaultExtension = "txt",
                FileTypeChoices =
                [
                    new FilePickerFileType("Text log")
                    {
                        Patterns = ["*.txt"],
                        MimeTypes = ["text/plain"]
                    }
                ]
            });

            if (file is null)
            {
                return;
            }

            var text = vm.CreateLogSaveText();
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek)
            {
                stream.SetLength(0);
            }

            await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true);
            await writer.WriteAsync(text);
            await writer.FlushAsync();
            vm.ReportLogSaved(file.Name);
        }
        catch (Exception)
        {
            vm.ReportLogSaveError("Could not save the log file.");
        }
    }

    private void OnSettingsBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CloseSettingsCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnResetConfirmBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CancelResetCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnResetConfirmModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnClearLogConfirmBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CancelClearLogCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnClearLogConfirmModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnSettingsModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnDriveChoiceBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CloseDriveChoiceCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnDriveChoiceModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnShareBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CloseShareCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnShareModalPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }
}
