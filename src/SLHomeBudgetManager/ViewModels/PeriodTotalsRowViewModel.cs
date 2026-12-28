using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class PeriodTotalsRowViewModel : ViewModelBase
{
    private string _weeklyText = string.Empty;
    private string _fortnightlyText = string.Empty;
    private string _monthlyText = string.Empty;
    private string _yearlyText = string.Empty;

    public PeriodTotalsRowViewModel(string label, decimal yearlyAmount, string accentHex, string labelForegroundHex, string fillHex)
    {
        Label = label;
        AccentBrush = Brush.Parse(accentHex);
        LabelForeground = Brush.Parse(labelForegroundHex);
        FillBrush = Brush.Parse(fillHex);
        Update(yearlyAmount);
    }

    public string Label { get; }

    public string WeeklyText
    {
        get => _weeklyText;
        private set => SetProperty(ref _weeklyText, value);
    }

    public string FortnightlyText
    {
        get => _fortnightlyText;
        private set => SetProperty(ref _fortnightlyText, value);
    }

    public string MonthlyText
    {
        get => _monthlyText;
        private set => SetProperty(ref _monthlyText, value);
    }

    public string YearlyText
    {
        get => _yearlyText;
        private set => SetProperty(ref _yearlyText, value);
    }

    public IBrush AccentBrush { get; }

    public IBrush LabelForeground { get; }

    public IBrush FillBrush { get; }

    public void Update(decimal yearlyAmount)
    {
        WeeklyText = MoneyMath.Format(MoneyMath.WeeklyFromYearly(yearlyAmount));
        FortnightlyText = MoneyMath.Format(MoneyMath.FortnightlyFromYearly(yearlyAmount));
        MonthlyText = MoneyMath.Format(MoneyMath.MonthlyFromYearly(yearlyAmount));
        YearlyText = MoneyMath.Format(yearlyAmount);
    }
}
