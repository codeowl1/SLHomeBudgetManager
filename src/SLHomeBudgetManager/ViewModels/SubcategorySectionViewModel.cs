using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class SubcategorySectionViewModel : ViewModelBase
{
    private readonly IBrush _fillBrush;
    private readonly IBrush _pulseBrush;
    private bool _isPulseHighlighted;
    private IBrush _headerBackground;
    private bool _isSelectMode;
    private bool _areAllSelected;
    private bool _isPartiallySelected;

    public SubcategorySectionViewModel(BudgetSubcategory subcategory, IReadOnlyList<BudgetLineViewModel> lines)
        : this(
            subcategory.Id,
            subcategory.Name,
            subcategory.FillHex,
            subcategory.AccentHex,
            subcategory.YearlyAmount,
            subcategory.ItemCount,
            lines)
    {
    }

    public SubcategorySectionViewModel(
        string id,
        string name,
        string fillHex,
        string accentHex,
        decimal yearlyAmount,
        int itemCount,
        IReadOnlyList<BudgetLineViewModel> lines)
    {
        Id = id;
        Name = name;
        WeeklyText = MoneyMath.Format(MoneyMath.WeeklyFromYearly(yearlyAmount));
        FortnightlyText = MoneyMath.Format(MoneyMath.FortnightlyFromYearly(yearlyAmount));
        MonthlyText = MoneyMath.Format(MoneyMath.MonthlyFromYearly(yearlyAmount));
        YearlyText = MoneyMath.Format(yearlyAmount);
        ItemCountText = itemCount == 1 ? "1 item" : itemCount + " items";
        _fillBrush = Brush.Parse(fillHex);
        _pulseBrush = ColourMath.DarkenBrush(fillHex);
        FillBrush = _fillBrush;
        PulseBrush = _pulseBrush;
        AccentBrush = Brush.Parse(accentHex);
        _headerBackground = _fillBrush;
        Lines = new ObservableCollection<BudgetLineViewModel>(lines);
        ToggleSelectAllCommand = new RelayCommand(_ => { });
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

    public ICommand ToggleSelectAllCommand { get; private set; }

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

    public bool IsSelectMode
    {
        get => _isSelectMode;
        set => SetProperty(ref _isSelectMode, value);
    }

    public bool AreAllSelected
    {
        get => _areAllSelected;
        set => SetProperty(ref _areAllSelected, value);
    }

    public bool IsPartiallySelected
    {
        get => _isPartiallySelected;
        set => SetProperty(ref _isPartiallySelected, value);
    }

    public void ConfigureSelect(bool isSelectMode, ICommand toggleSelectAllCommand)
    {
        ToggleSelectAllCommand = toggleSelectAllCommand;
        IsSelectMode = isSelectMode;
        RefreshSelectionState();
        OnPropertyChanged(nameof(ToggleSelectAllCommand));
    }

    public void RefreshSelectionState()
    {
        var selected = 0;
        for (var i = 0; i < Lines.Count; i++)
        {
            if (Lines[i].IsSelected)
            {
                selected++;
            }
        }

        AreAllSelected = Lines.Count > 0 && selected == Lines.Count;
        IsPartiallySelected = selected > 0 && selected < Lines.Count;
    }
}
