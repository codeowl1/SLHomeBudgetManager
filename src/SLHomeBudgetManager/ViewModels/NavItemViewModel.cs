using System.Windows.Input;
using Avalonia.Media;

namespace SLHomeBudgetManager.ViewModels;

public sealed class NavItemViewModel : ViewModelBase
{
    private bool _isSelected;

    public NavItemViewModel(
        string id,
        string title,
        string accentHex,
        ICommand navigateCommand,
        bool showDividerBefore = false,
        bool showDividerAfter = false)
    {
        Id = id;
        Title = title;
        AccentBrush = Brush.Parse(accentHex);
        NavigateCommand = navigateCommand;
        ShowDividerBefore = showDividerBefore;
        ShowDividerAfter = showDividerAfter;
    }

    public string Id { get; }

    public string Title { get; }

    public IBrush AccentBrush { get; }

    public ICommand NavigateCommand { get; }

    public bool ShowDividerBefore { get; }

    public bool ShowDividerAfter { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
