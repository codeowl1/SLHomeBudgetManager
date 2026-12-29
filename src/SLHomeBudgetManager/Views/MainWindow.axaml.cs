using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using SLHomeBudgetManager.Data;
using SLHomeBudgetManager.ViewModels;

namespace SLHomeBudgetManager.Views;

public partial class MainWindow : Window
{
    private MainWindowViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        KeyDown += OnWindowKeyDown;
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.ExportBackupRequested -= OnExportBackupRequested;
            _viewModel.LoadBackupRequested -= OnLoadBackupRequested;
        }

        _viewModel = DataContext as MainWindowViewModel;
        if (_viewModel is not null)
        {
            _viewModel.ExportBackupRequested += OnExportBackupRequested;
            _viewModel.LoadBackupRequested += OnLoadBackupRequested;
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (e.Key == Key.Enter && IsDeleteConfirmOpen(vm))
        {
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Escape)
        {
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

        if (vm.IsReleaseNotesVisible)
        {
            vm.CloseReleaseNotesCommand.Execute(null);
            e.Handled = true;
        }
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
}
