using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class SummaryMetricViewModel : ViewModelBase
{
    private decimal _yearlyAmount;
    private decimal _weeklyAmount;
    private decimal _fortnightlyAmount;
    private decimal _monthlyAmount;
    private string _weeklyText = string.Empty;
    private string _fortnightlyText = string.Empty;
    private string _monthlyText = string.Empty;
    private string _yearlyText = string.Empty;
    private IBrush _weeklyBrush = RemainingColour.ZeroBrush;
    private IBrush _fortnightlyBrush = RemainingColour.ZeroBrush;
    private IBrush _monthlyBrush = RemainingColour.ZeroBrush;
    private IBrush _yearlyBrush = RemainingColour.ZeroBrush;

    public SummaryMetricViewModel(
        string title,
        string caption,
        decimal yearlyAmount,
        string accentHex,
        string fillHex)
    {
        Title = title;
        Caption = caption;
        AccentBrush = Brush.Parse(accentHex);
        FillBrush = Brush.Parse(fillHex);
        SoftFillBrush = Brush.Parse(fillHex);
        Update(yearlyAmount);
    }

    public string Title { get; }

    public string Caption { get; }

    public decimal YearlyAmount
    {
        get => _yearlyAmount;
        private set => SetProperty(ref _yearlyAmount, value);
    }

    public decimal WeeklyAmount
    {
        get => _weeklyAmount;
        private set => SetProperty(ref _weeklyAmount, value);
    }

    public decimal FortnightlyAmount
    {
        get => _fortnightlyAmount;
        private set => SetProperty(ref _fortnightlyAmount, value);
    }

    public decimal MonthlyAmount
    {
        get => _monthlyAmount;
        private set => SetProperty(ref _monthlyAmount, value);
    }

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

    public IBrush FillBrush { get; }

    public IBrush SoftFillBrush { get; }

    public void Update(decimal yearlyAmount)
    {
        YearlyAmount = yearlyAmount;
        WeeklyAmount = MoneyMath.WeeklyFromYearly(yearlyAmount);
        FortnightlyAmount = MoneyMath.FortnightlyFromYearly(yearlyAmount);
        MonthlyAmount = MoneyMath.MonthlyFromYearly(yearlyAmount);
        WeeklyText = MoneyMath.Format(WeeklyAmount);
        FortnightlyText = MoneyMath.Format(FortnightlyAmount);
        MonthlyText = MoneyMath.Format(MonthlyAmount);
        YearlyText = MoneyMath.Format(yearlyAmount);
        WeeklyBrush = RemainingColour.BrushFor(WeeklyAmount);
        FortnightlyBrush = RemainingColour.BrushFor(FortnightlyAmount);
        MonthlyBrush = RemainingColour.BrushFor(MonthlyAmount);
        YearlyBrush = RemainingColour.BrushFor(yearlyAmount);
    }

    public string AmountFor(BudgetPeriod period) => MoneyMath.Format(AmountValueFor(period));

    public IBrush AmountBrushFor(BudgetPeriod period) => RemainingColour.BrushFor(AmountValueFor(period));

    public decimal AmountValueFor(BudgetPeriod period) => MoneyMath.ForPeriod(YearlyAmount, period);
}
