using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class SubcategorySectionViewModel : ViewModelBase
{
    private static readonly IBrush PulseFillBrush = Brush.Parse("#F6E7A8");
    private static readonly IBrush PulseBorderBrush = Brush.Parse("#D97706");
    private readonly IBrush _fillBrush;
    private bool _isPulseHighlighted;
    private IBrush _headerBackground;
    private IBrush _headerBorderBrush;
    private Thickness _headerBorderThickness;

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
        FillBrush = _fillBrush;
        AccentBrush = Brush.Parse(subcategory.AccentHex);
        _headerBackground = _fillBrush;
        _headerBorderBrush = Brushes.Transparent;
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

    public IBrush AccentBrush { get; }

    public ObservableCollection<BudgetLineViewModel> Lines { get; }

    public bool IsPulseHighlighted
    {
        get => _isPulseHighlighted;
        set
        {
            if (SetProperty(ref _isPulseHighlighted, value))
            {
                HeaderBackground = value ? PulseFillBrush : _fillBrush;
                HeaderBorderBrush = value ? PulseBorderBrush : Brushes.Transparent;
                HeaderBorderThickness = value ? new Thickness(2) : new Thickness(0);
            }
        }
    }

    public IBrush HeaderBackground
    {
        get => _headerBackground;
        private set => SetProperty(ref _headerBackground, value);
    }

    public IBrush HeaderBorderBrush
    {
        get => _headerBorderBrush;
        private set => SetProperty(ref _headerBorderBrush, value);
    }

    public Thickness HeaderBorderThickness
    {
        get => _headerBorderThickness;
        private set => SetProperty(ref _headerBorderThickness, value);
    }
}
