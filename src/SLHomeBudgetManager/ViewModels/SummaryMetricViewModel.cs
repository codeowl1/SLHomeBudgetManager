using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class SummaryMetricViewModel : ViewModelBase
{
    private decimal _yearlyAmount;
    private string _weeklyText = string.Empty;
    private string _fortnightlyText = string.Empty;
    private string _monthlyText = string.Empty;
    private string _yearlyText = string.Empty;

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

    public IBrush FillBrush { get; }

    public IBrush SoftFillBrush { get; }

    public void Update(decimal yearlyAmount)
    {
        YearlyAmount = yearlyAmount;
        WeeklyText = MoneyMath.Format(MoneyMath.WeeklyFromYearly(yearlyAmount));
        FortnightlyText = MoneyMath.Format(MoneyMath.FortnightlyFromYearly(yearlyAmount));
        MonthlyText = MoneyMath.Format(MoneyMath.MonthlyFromYearly(yearlyAmount));
        YearlyText = MoneyMath.Format(yearlyAmount);
    }

    public string AmountFor(BudgetPeriod period) => MoneyMath.Format(MoneyMath.ForPeriod(YearlyAmount, period));
}
