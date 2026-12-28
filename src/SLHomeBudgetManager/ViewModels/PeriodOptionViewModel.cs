using System.Windows.Input;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class PeriodOptionViewModel : ViewModelBase
{
    private bool _isSelected;

    public PeriodOptionViewModel(BudgetPeriod period, ICommand selectCommand)
    {
        Period = period;
        Label = MoneyMath.FormatPeriod(period);
        SelectCommand = selectCommand;
    }

    public BudgetPeriod Period { get; }

    public string Label { get; }

    public ICommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
