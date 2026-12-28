using System.Collections.ObjectModel;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class SubcategorySectionViewModel : ViewModelBase
{
    private readonly IBrush _fillBrush;
    private readonly IBrush _pulseBrush;
    private bool _isPulseHighlighted;
    private IBrush _headerBackground;

    public SubcategorySectionViewModel(BudgetSubcategory subcategory, IReadOnlyList<BudgetLineViewModel> lines)
    {
        Id = subcategory.Id;
        Name = subcategory.Name;
        WeeklyText = MoneyMath.Format(subcategory.WeeklyAmount);
        FortnightlyText = MoneyMath.Format(subcategory.FortnightlyAmount);
        MonthlyText = MoneyMath.Format(subcategory.MonthlyAmount);
        YearlyText = MoneyMath.Format(subcategory.YearlyAmount);
        ItemCountText = subcategory.ItemCount == 1 ? "1 item" : subcategory.ItemCount + " items";
        _fillBrush = Brush.Parse(subcategory.FillHex);
        _pulseBrush = ColourMath.DarkenBrush(subcategory.FillHex);
        FillBrush = _fillBrush;
        PulseBrush = _pulseBrush;
        AccentBrush = Brush.Parse(subcategory.AccentHex);
        _headerBackground = _fillBrush;
        Lines = new ObservableCollection<BudgetLineViewModel>(lines);
    }

    public string Id { get; }

    public string Name { get; }

    public string WeeklyText { get; }

    public string FortnightlyText { get; }

    public string MonthlyText { get; }

    public string YearlyText { get; }

    public string ItemCountText { get; }

    public IBrush FillBrush { get; }

    public IBrush PulseBrush { get; }

    public IBrush AccentBrush { get; }

    public ObservableCollection<BudgetLineViewModel> Lines { get; }

    public bool IsPulseHighlighted
    {
        get => _isPulseHighlighted;
        set
        {
            if (SetProperty(ref _isPulseHighlighted, value))
            {
                HeaderBackground = value ? _pulseBrush : _fillBrush;
            }
        }
    }

    public IBrush HeaderBackground
    {
        get => _headerBackground;
        private set => SetProperty(ref _headerBackground, value);
    }
}
