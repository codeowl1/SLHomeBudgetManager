using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SLHomeBudgetManager.Data;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager;

public partial class App : Application
{
    public string? InitialPageId { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = CreateMainWindow(InitialPageId);
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            singleView.MainView = CreateShell(InitialPageId);
        }

        base.OnFrameworkInitializationCompleted();
    }

    public static MainWindow CreateMainWindow(
        string? initialPageId,
        bool checkForUpdatesOnStartup = true,
        bool historyPreview = false,
        bool bulkAssignPreview = false)
    {
        MainWindowViewModel vm;
        if (checkForUpdatesOnStartup)
        {
            vm = new MainWindowViewModel();
        }
        else if (historyPreview)
        {
            vm = new MainWindowViewModel(SampleBudget.CreateHistoryPreview(), checkForUpdatesOnStartup: false);
        }
        else if (bulkAssignPreview)
        {
            vm = new MainWindowViewModel(SampleBudget.CreateBulkAssignPreview(), store: null, checkForUpdatesOnStartup: false);
        }
        else
        {
            vm = new MainWindowViewModel(SampleBudget.Create(), store: null, checkForUpdatesOnStartup: false);
        }

        if (!string.IsNullOrWhiteSpace(initialPageId))
        {
            vm.ShowPage(initialPageId);
        }

        return new MainWindow
        {
            DataContext = vm
        };
    }

    public static MainWindow CreateShell(string? initialPageId) => CreateMainWindow(initialPageId);
}
