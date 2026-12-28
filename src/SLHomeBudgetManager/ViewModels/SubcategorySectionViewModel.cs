using System.Collections.ObjectModel;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class SubcategorySectionViewModel : ViewModelBase
{
    public SubcategorySectionViewModel(BudgetSubcategory subcategory, IReadOnlyList<BudgetLineViewModel> lines)
    {
        Id = subcategory.Id;
        Name = subcategory.Name;
        WeeklyText = MoneyMath.Format(subcategory.WeeklyAmount);
        MonthlyText = MoneyMath.Format(subcategory.MonthlyAmount);
        YearlyText = MoneyMath.Format(subcategory.YearlyAmount);
        ItemCountText = subcategory.ItemCount == 1 ? "1 item" : subcategory.ItemCount + " items";
        FillBrush = Brush.Parse(subcategory.FillHex);
        AccentBrush = Brush.Parse(subcategory.AccentHex);
        Lines = new ObservableCollection<BudgetLineViewModel>(lines);
    }

    public string Id { get; }

    public string Name { get; }

    public string WeeklyText { get; }

    public string MonthlyText { get; }

    public string YearlyText { get; }

    public string ItemCountText { get; }

    public IBrush FillBrush { get; }

    public IBrush AccentBrush { get; }

    public ObservableCollection<BudgetLineViewModel> Lines { get; }
}
