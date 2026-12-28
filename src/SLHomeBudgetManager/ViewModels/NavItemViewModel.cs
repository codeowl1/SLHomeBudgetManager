using System.Windows.Input;
using Avalonia.Media;

namespace SLHomeBudgetManager.ViewModels;

public sealed class NavItemViewModel : ViewModelBase
{
    private bool _isSelected;

    public NavItemViewModel(string id, string title, string accentHex, ICommand navigateCommand)
    {
        Id = id;
        Title = title;
        AccentBrush = Brush.Parse(accentHex);
        NavigateCommand = navigateCommand;
    }

    public string Id { get; }

    public string Title { get; }

    public IBrush AccentBrush { get; }

    public ICommand NavigateCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
