using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class SummaryMetricViewModel : ViewModelBase
{
    public SummaryMetricViewModel(
        string title,
        string caption,
        decimal yearlyAmount,
        string accentHex,
        string fillHex)
    {
        Title = title;
        Caption = caption;
        YearlyAmount = yearlyAmount;
        WeeklyText = MoneyMath.Format(MoneyMath.WeeklyFromYearly(yearlyAmount));
        FortnightlyText = MoneyMath.Format(MoneyMath.FortnightlyFromYearly(yearlyAmount));
        MonthlyText = MoneyMath.Format(MoneyMath.MonthlyFromYearly(yearlyAmount));
        YearlyText = MoneyMath.Format(yearlyAmount);
        AccentBrush = Brush.Parse(accentHex);
        FillBrush = Brush.Parse(fillHex);
        SoftFillBrush = Brush.Parse(fillHex);
    }

    public string Title { get; }

    public string Caption { get; }

    public decimal YearlyAmount { get; }

    public string WeeklyText { get; }

    public string FortnightlyText { get; }

    public string MonthlyText { get; }

    public string YearlyText { get; }

    public IBrush AccentBrush { get; }

    public IBrush FillBrush { get; }

    public IBrush SoftFillBrush { get; }

    public string AmountFor(BudgetPeriod period) => MoneyMath.Format(MoneyMath.ForPeriod(YearlyAmount, period));
}
