using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class PeriodTotalsRowViewModel : ViewModelBase
{
    public PeriodTotalsRowViewModel(string label, decimal yearlyAmount, string accentHex, string labelForegroundHex, string fillHex)
    {
        Label = label;
        WeeklyText = MoneyMath.Format(MoneyMath.WeeklyFromYearly(yearlyAmount));
        FortnightlyText = MoneyMath.Format(MoneyMath.FortnightlyFromYearly(yearlyAmount));
        MonthlyText = MoneyMath.Format(MoneyMath.MonthlyFromYearly(yearlyAmount));
        YearlyText = MoneyMath.Format(yearlyAmount);
        AccentBrush = Brush.Parse(accentHex);
        LabelForeground = Brush.Parse(labelForegroundHex);
        FillBrush = Brush.Parse(fillHex);
    }

    public string Label { get; }

    public string WeeklyText { get; }

    public string FortnightlyText { get; }

    public string MonthlyText { get; }

    public string YearlyText { get; }

    public IBrush AccentBrush { get; }

    public IBrush LabelForeground { get; }

    public IBrush FillBrush { get; }
}
