using System.Windows.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class OutgoingCategoryRowViewModel : ViewModelBase
{
    public OutgoingCategoryRowViewModel(BudgetCategory category, decimal outgoingYearly, ICommand openCommand)
    {
        Id = category.Id;
        Name = category.Name;
        WeeklyText = MoneyMath.Format(category.WeeklyAmount);
        MonthlyText = MoneyMath.Format(category.MonthlyAmount);
        YearlyText = MoneyMath.Format(category.YearlyAmount);
        SharePercent = outgoingYearly <= 0m ? 0m : decimal.Round(category.YearlyAmount / outgoingYearly * 100m, 1);
        ShareText = SharePercent.ToString("0.0", MoneyMath.CurrencyCulture) + "%";
        ShareBarWidth = (double)SharePercent;
        AccentBrush = Brush.Parse(category.AccentHex);
        SoftFillBrush = Brush.Parse(category.SoftFillHex);
        ItemCountText = category.ItemCount == 1 ? "1 item" : category.ItemCount + " items";
        OpenCommand = openCommand;
    }

    public string Id { get; }

    public string Name { get; }

    public string WeeklyText { get; }

    public string MonthlyText { get; }

    public string YearlyText { get; }

    public decimal SharePercent { get; }

    public string ShareText { get; }

    public double ShareBarWidth { get; }

    public IBrush AccentBrush { get; }

    public IBrush SoftFillBrush { get; }

    public string ItemCountText { get; }

    public ICommand OpenCommand { get; }
}
