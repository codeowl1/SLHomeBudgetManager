using System.Windows.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class SubcategoryCardViewModel : ViewModelBase
{
    private string _weeklyText = string.Empty;
    private string _monthlyText = string.Empty;
    private string _yearlyText = string.Empty;
    private decimal _sharePercent;
    private string _shareText = string.Empty;
    private string _itemCountText = string.Empty;

    public SubcategoryCardViewModel(BudgetSubcategory subcategory, decimal livingYearly, ICommand openCommand)
    {
        Id = subcategory.Id;
        Name = subcategory.Name;
        FillBrush = Brush.Parse(subcategory.FillHex);
        AccentBrush = Brush.Parse(subcategory.AccentHex);
        OpenCommand = openCommand;
        Update(subcategory, livingYearly);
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

    public string ItemCountText
    {
        get => _itemCountText;
        private set => SetProperty(ref _itemCountText, value);
    }

    public IBrush FillBrush { get; }

    public IBrush AccentBrush { get; }

    public ICommand OpenCommand { get; }

    public void Update(BudgetSubcategory subcategory, decimal livingYearly)
    {
        WeeklyText = MoneyMath.Format(subcategory.WeeklyAmount);
        MonthlyText = MoneyMath.Format(subcategory.MonthlyAmount);
        YearlyText = MoneyMath.Format(subcategory.YearlyAmount);
        SharePercent = livingYearly <= 0m ? 0m : decimal.Round(subcategory.YearlyAmount / livingYearly * 100m, 1);
        ShareText = SharePercent.ToString("0.0", MoneyMath.CurrencyCulture) + "%";
        ItemCountText = subcategory.ItemCount == 1 ? "1 item" : subcategory.ItemCount + " items";
    }
}
