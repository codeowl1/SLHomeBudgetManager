using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class CategoryDetailViewModel : ViewModelBase
{
    private readonly BudgetCategory _category;
    private readonly Action _goBack;
    private string _searchText = string.Empty;
    private string _statusMessage = "Sample data from Budget Template 1.1. Add Item is a mockup stub.";
    private bool _highlightWeekly = true;
    private bool _highlightMonthly;
    private bool _highlightYearly;

    public CategoryDetailViewModel(BudgetCategory category, Action goBack, string? focusSubcategoryId = null)
    {
        _category = category;
        _goBack = goBack;
        FocusSubcategoryId = focusSubcategoryId;
        Title = category.Name;
        Breadcrumb = "Dashboard  /  " + category.Name;
        NameColumnHeader = category.IsIncome ? "Source" : "Item";
        SubtotalWeeklyText = MoneyMath.Format(category.WeeklyAmount);
        SubtotalMonthlyText = MoneyMath.Format(category.MonthlyAmount);
        SubtotalYearlyText = MoneyMath.Format(category.YearlyAmount);
        SubtotalFortnightlyText = MoneyMath.Format(category.FortnightlyAmount);
        ItemCountText = category.ItemCount == 1 ? "1 item" : category.ItemCount + " items";
        AccentBrush = Brush.Parse(category.AccentHex);
        TitleBarBrush = Brush.Parse(category.TitleBarHex);
        SoftFillBrush = Brush.Parse(category.SoftFillHex);
        HasSubcategories = category.HasSubcategories;
        IsFlatList = !category.HasSubcategories;
        SearchPlaceholder = category.IsIncome ? "Filter income sources" : "Filter items";
        GoBackCommand = new RelayCommand(GoBack);
        AddItemCommand = new RelayCommand(AddItem);
        SelectPeriodCommand = new RelayCommand(SelectPeriod);
        RebuildVisibleRows();
    }

    public string Title { get; }

    public string Breadcrumb { get; }

    public string NameColumnHeader { get; }

    public string SubtotalWeeklyText { get; }

    public string SubtotalMonthlyText { get; }

    public string SubtotalYearlyText { get; }

    public string SubtotalFortnightlyText { get; }

    public string ItemCountText { get; }

    public IBrush AccentBrush { get; }

    public IBrush TitleBarBrush { get; }

    public IBrush SoftFillBrush { get; }

    public bool HasSubcategories { get; }

    public bool IsFlatList { get; }

    public string SearchPlaceholder { get; }

    public string? FocusSubcategoryId { get; }

    public ObservableCollection<SubcategorySectionViewModel> VisibleSections { get; } = [];

    public ObservableCollection<BudgetLineViewModel> VisibleLines { get; } = [];

    public ICommand GoBackCommand { get; }

    public ICommand AddItemCommand { get; }

    public ICommand SelectPeriodCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                RebuildVisibleRows();
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool HighlightWeekly
    {
        get => _highlightWeekly;
        private set => SetProperty(ref _highlightWeekly, value);
    }

    public bool HighlightMonthly
    {
        get => _highlightMonthly;
        private set => SetProperty(ref _highlightMonthly, value);
    }

    public bool HighlightYearly
    {
        get => _highlightYearly;
        private set => SetProperty(ref _highlightYearly, value);
    }

    private void GoBack() => _goBack();

    private void AddItem()
    {
        StatusMessage = "Add Item is a mockup stub in this build. Sample rows stay read-only so the spreadsheet figures remain intact.";
    }

    private void SelectPeriod(object? parameter)
    {
        var period = parameter as string;
        HighlightWeekly = string.Equals(period, "Weekly", StringComparison.Ordinal);
        HighlightMonthly = string.Equals(period, "Monthly", StringComparison.Ordinal);
        HighlightYearly = string.Equals(period, "Yearly", StringComparison.Ordinal);
        StatusMessage = "Highlighting " + period + " amounts. Weekly, monthly, and yearly columns stay visible.";
    }

    private void RebuildVisibleRows()
    {
        var query = SearchText.Trim();
        VisibleSections.Clear();
        VisibleLines.Clear();

        if (_category.HasSubcategories)
        {
            for (var i = 0; i < _category.Subcategories.Count; i++)
            {
                var subcategory = _category.Subcategories[i];
                var lines = FilterItems(subcategory.Items, subcategory.FillHex, query, subcategory.Name);
                if (lines.Count == 0)
                {
                    continue;
                }

                VisibleSections.Add(new SubcategorySectionViewModel(subcategory, lines));
            }

            return;
        }

        var flat = FilterItems(_category.Items, fillHex: null, query, categoryName: null);
        for (var i = 0; i < flat.Count; i++)
        {
            VisibleLines.Add(flat[i]);
        }
    }

    private static List<BudgetLineViewModel> FilterItems(
        IReadOnlyList<BudgetItem> items,
        string? fillHex,
        string query,
        string? categoryName)
    {
        var lines = new List<BudgetLineViewModel>();
        var categoryMatches = categoryName is not null
            && query.Length > 0
            && categoryName.Contains(query, StringComparison.OrdinalIgnoreCase);

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (query.Length == 0
                || categoryMatches
                || item.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                lines.Add(new BudgetLineViewModel(item, fillHex));
            }
        }

        return lines;
    }
}
