using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class BudgetLineViewModel : ViewModelBase
{
    public BudgetLineViewModel(BudgetItem item, string? fillHex = null)
    {
        Name = item.Name;
        WeeklyAmount = item.WeeklyAmount;
        MonthlyAmount = item.MonthlyAmount;
        YearlyAmount = item.YearlyAmount;
        WeeklyText = MoneyMath.Format(item.WeeklyAmount);
        MonthlyText = MoneyMath.Format(item.MonthlyAmount);
        YearlyText = MoneyMath.Format(item.YearlyAmount);
        NameFillBrush = fillHex is null ? Brushes.Transparent : Brush.Parse(fillHex);
        IsZero = item.YearlyAmount == 0m;
    }

    public string Name { get; }

    public decimal WeeklyAmount { get; }

    public decimal MonthlyAmount { get; }

    public decimal YearlyAmount { get; }

    public string WeeklyText { get; }

    public string MonthlyText { get; }

    public string YearlyText { get; }

    public IBrush NameFillBrush { get; }

    public bool IsZero { get; }
}
