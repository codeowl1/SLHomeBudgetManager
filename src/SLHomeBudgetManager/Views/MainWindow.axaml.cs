using Avalonia.Controls;
using Avalonia.Input;
using SLHomeBudgetManager.ViewModels;

namespace SLHomeBudgetManager.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        KeyDown += OnWindowKeyDown;
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        if (DataContext is MainWindowViewModel vm && vm.IsReleaseNotesVisible)
        {
            vm.CloseReleaseNotesCommand.Execute(null);
            e.Handled = true;
        }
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
