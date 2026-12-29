using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class PeriodTotalsRowViewModel : ViewModelBase
{
    private string _weeklyText = string.Empty;
    private string _fortnightlyText = string.Empty;
    private string _monthlyText = string.Empty;
    private string _yearlyText = string.Empty;
    private IBrush _weeklyBrush = RemainingColour.ZeroBrush;
    private IBrush _fortnightlyBrush = RemainingColour.ZeroBrush;
    private IBrush _monthlyBrush = RemainingColour.ZeroBrush;
    private IBrush _yearlyBrush = RemainingColour.ZeroBrush;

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

    public IBrush WeeklyBrush
    {
        get => _weeklyBrush;
        private set => SetProperty(ref _weeklyBrush, value);
    }

    public IBrush FortnightlyBrush
    {
        get => _fortnightlyBrush;
        private set => SetProperty(ref _fortnightlyBrush, value);
    }

    public IBrush MonthlyBrush
    {
        get => _monthlyBrush;
        private set => SetProperty(ref _monthlyBrush, value);
    }

    public IBrush YearlyBrush
    {
        get => _yearlyBrush;
        private set => SetProperty(ref _yearlyBrush, value);
    }

    public IBrush AccentBrush { get; }

    public IBrush LabelForeground { get; }

    public IBrush FillBrush { get; }

    public void Update(decimal yearlyAmount)
    {
        var weekly = MoneyMath.WeeklyFromYearly(yearlyAmount);
        var fortnightly = MoneyMath.FortnightlyFromYearly(yearlyAmount);
        var monthly = MoneyMath.MonthlyFromYearly(yearlyAmount);
        WeeklyText = MoneyMath.Format(weekly);
        FortnightlyText = MoneyMath.Format(fortnightly);
        MonthlyText = MoneyMath.Format(monthly);
        YearlyText = MoneyMath.Format(yearlyAmount);
        WeeklyBrush = RemainingColour.BrushFor(weekly);
        FortnightlyBrush = RemainingColour.BrushFor(fortnightly);
        MonthlyBrush = RemainingColour.BrushFor(monthly);
        YearlyBrush = RemainingColour.BrushFor(yearlyAmount);
    }
}
