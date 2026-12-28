using System.Windows.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class OutgoingCategoryRowViewModel : ViewModelBase
{
    private string _weeklyText = string.Empty;
    private string _monthlyText = string.Empty;
    private string _yearlyText = string.Empty;
    private decimal _sharePercent;
    private string _shareText = string.Empty;
    private double _shareBarWidth;
    private string _itemCountText = string.Empty;

    public OutgoingCategoryRowViewModel(BudgetCategory category, decimal outgoingYearly, ICommand openCommand)
    {
        Id = category.Id;
        Name = category.Name;
        AccentBrush = Brush.Parse(category.AccentHex);
        SoftFillBrush = Brush.Parse(category.SoftFillHex);
        OpenCommand = openCommand;
        Update(category, outgoingYearly);
    }

    public string Id { get; }

    public string Name { get; }

    public string WeeklyText
    {
        get => _weeklyText;
        private set => SetProperty(ref _weeklyText, value);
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

    public decimal SharePercent
    {
        get => _sharePercent;
        private set => SetProperty(ref _sharePercent, value);
    }

    public string ShareText
    {
        get => _shareText;
        private set => SetProperty(ref _shareText, value);
    }

    public double ShareBarWidth
    {
        get => _shareBarWidth;
        private set => SetProperty(ref _shareBarWidth, value);
    }

    public IBrush AccentBrush { get; }

    public IBrush SoftFillBrush { get; }

    public string ItemCountText
    {
        get => _itemCountText;
        private set => SetProperty(ref _itemCountText, value);
    }

    public ICommand OpenCommand { get; }

    public void Update(BudgetCategory category, decimal outgoingYearly)
    {
        WeeklyText = MoneyMath.Format(category.WeeklyAmount);
        MonthlyText = MoneyMath.Format(category.MonthlyAmount);
        YearlyText = MoneyMath.Format(category.YearlyAmount);
        SharePercent = outgoingYearly <= 0m ? 0m : decimal.Round(category.YearlyAmount / outgoingYearly * 100m, 1);
        ShareText = SharePercent.ToString("0.0", MoneyMath.CurrencyCulture) + "%";
        ShareBarWidth = (double)SharePercent;
        ItemCountText = category.ItemCount == 1 ? "1 item" : category.ItemCount + " items";
    }
}
