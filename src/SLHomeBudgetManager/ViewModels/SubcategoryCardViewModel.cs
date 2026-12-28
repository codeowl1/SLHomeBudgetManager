using System.Windows.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class SubcategoryCardViewModel : ViewModelBase
{
    public SubcategoryCardViewModel(BudgetSubcategory subcategory, decimal livingYearly, ICommand openCommand)
    {
        Id = subcategory.Id;
        Name = subcategory.Name;
        WeeklyText = MoneyMath.Format(subcategory.WeeklyAmount);
        MonthlyText = MoneyMath.Format(subcategory.MonthlyAmount);
        YearlyText = MoneyMath.Format(subcategory.YearlyAmount);
        SharePercent = livingYearly <= 0m ? 0m : decimal.Round(subcategory.YearlyAmount / livingYearly * 100m, 1);
        ShareText = SharePercent.ToString("0.0", MoneyMath.CurrencyCulture) + "%";
        ItemCountText = subcategory.ItemCount == 1 ? "1 item" : subcategory.ItemCount + " items";
        FillBrush = Brush.Parse(subcategory.FillHex);
        AccentBrush = Brush.Parse(subcategory.AccentHex);
        OpenCommand = openCommand;
    }

    public string Id { get; }

    public string Name { get; }

    public string WeeklyText { get; }

    public string MonthlyText { get; }

    public string YearlyText { get; }

    public decimal SharePercent { get; }

    public string ShareText { get; }

    public string ItemCountText { get; }

    public IBrush FillBrush { get; }

    public IBrush AccentBrush { get; }

    public ICommand OpenCommand { get; }
}
