using System.Windows.Input;

namespace SLHomeBudgetManager.ViewModels;

public sealed class YearOptionViewModel : ViewModelBase
{
    private bool _isSelected;

    public YearOptionViewModel(int year, ICommand selectCommand)
    {
        Year = year;
        Label = year.ToString();
        SelectCommand = selectCommand;
    }

    public int Year { get; }

    public string Label { get; }

    public ICommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
