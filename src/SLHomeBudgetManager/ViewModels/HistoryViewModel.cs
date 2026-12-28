using System.Collections.ObjectModel;
using System.Windows.Input;
using SLHomeBudgetManager.Controls;
using SLHomeBudgetManager.Data;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class HistoryViewModel : ViewModelBase
{
    public const string OverviewScopeId = "overview";
    public const string CategoriesScopeId = "categories";
    public const string SubcategoriesScopeId = "subcategories";
    public const string ItemScopeId = "item";

    private readonly BudgetArchive _archive;
    private readonly Action _createNextYear;
    private readonly Dictionary<string, bool> _seriesVisibility = new(StringComparer.Ordinal);
    private string _scopeId = OverviewScopeId;
    private string _selectedCategoryId = SampleBudget.LivingExpensesId;
    private string _selectedItemName = "House Insurance";
    private HistoryChoiceViewModel? _selectedItem;
    private string _chartCaption = string.Empty;
    private string _emptyStateTitle = string.Empty;
    private string _emptyStateBody = string.Empty;
    private bool _hasMultipleYears;
    private bool _showCategoryPicker;
    private bool _showItemPicker;
    private bool _showSeriesToggles;
    private IReadOnlyList<TrendChartSeries> _chartSeries = [];

    public HistoryViewModel(BudgetArchive archive, Action createNextYear)
    {
        _archive = archive;
        _createNextYear = createNextYear;
        SelectScopeCommand = new RelayCommand(SelectScope);
        SelectCategoryCommand = new RelayCommand(SelectCategory);
        SelectItemCommand = new RelayCommand(SelectItem);
        ToggleSeriesCommand = new RelayCommand(ToggleSeries);
        CreateNextYearCommand = new RelayCommand(_ => _createNextYear());

        ScopeOptions =
        [
            new HistoryScopeOptionViewModel(OverviewScopeId, "Overview", SelectScopeCommand),
            new HistoryScopeOptionViewModel(CategoriesScopeId, "Categories", SelectScopeCommand),
            new HistoryScopeOptionViewModel(SubcategoriesScopeId, "Subcategories", SelectScopeCommand),
            new HistoryScopeOptionViewModel(ItemScopeId, "Item", SelectScopeCommand)
        ];

        CategoryOptions = [];
        ItemOptions = [];
        SeriesToggles = [];
        TableRows = [];
        Refresh();
    }

    public ObservableCollection<HistoryScopeOptionViewModel> ScopeOptions { get; }

    public ObservableCollection<HistoryChoiceViewModel> CategoryOptions { get; }

    public ObservableCollection<HistoryChoiceViewModel> ItemOptions { get; }

    public ObservableCollection<HistorySeriesToggleViewModel> SeriesToggles { get; }

    public ObservableCollection<HistoryTableRowViewModel> TableRows { get; }

    public ICommand SelectScopeCommand { get; }

    public ICommand SelectCategoryCommand { get; }

    public ICommand SelectItemCommand { get; }

    public ICommand ToggleSeriesCommand { get; }

    public ICommand CreateNextYearCommand { get; }

    public IReadOnlyList<TrendChartSeries> ChartSeries
    {
        get => _chartSeries;
        private set => SetProperty(ref _chartSeries, value);
    }

    public string ChartCaption
    {
        get => _chartCaption;
        private set => SetProperty(ref _chartCaption, value);
    }

    public bool HasMultipleYears
    {
        get => _hasMultipleYears;
        private set
        {
            if (SetProperty(ref _hasMultipleYears, value))
            {
                OnPropertyChanged(nameof(ShowSingleYearState));
            }
        }
    }

    public bool ShowSingleYearState => !HasMultipleYears;

    public string EmptyStateTitle
    {
        get => _emptyStateTitle;
        private set => SetProperty(ref _emptyStateTitle, value);
    }

    public string EmptyStateBody
    {
        get => _emptyStateBody;
        private set => SetProperty(ref _emptyStateBody, value);
    }

    public bool ShowCategoryPicker
    {
        get => _showCategoryPicker;
        private set => SetProperty(ref _showCategoryPicker, value);
    }

    public bool ShowItemPicker
    {
        get => _showItemPicker;
        private set => SetProperty(ref _showItemPicker, value);
    }

    public bool ShowSeriesToggles
    {
        get => _showSeriesToggles;
        private set => SetProperty(ref _showSeriesToggles, value);
    }

    public HistoryChoiceViewModel? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (SetProperty(ref _selectedItem, value)
                && value is not null
                && !string.Equals(_selectedItemName, value.Id, StringComparison.Ordinal))
            {
                _selectedItemName = value.Id;
                Refresh();
            }
        }
    }

    public void Refresh()
    {
        HasMultipleYears = _archive.YearCount > 1;
        EmptyStateTitle = "Trends appear after a second year";
        EmptyStateBody = "History compares yearly totals once you add another budget year. Create "
            + (_archive.HighestYear + 1)
            + " from the current snapshot, then adjust amounts to see dollar and percent change.";

        RebuildCategoryOptions();
        RebuildItemOptions();
        RebuildScopeSelection();
        ShowCategoryPicker = HasMultipleYears
            && (string.Equals(_scopeId, SubcategoriesScopeId, StringComparison.Ordinal)
                || string.Equals(_scopeId, ItemScopeId, StringComparison.Ordinal));
        ShowItemPicker = HasMultipleYears && string.Equals(_scopeId, ItemScopeId, StringComparison.Ordinal);
        ShowSeriesToggles = HasMultipleYears
            && !string.Equals(_scopeId, ItemScopeId, StringComparison.Ordinal);

        if (!HasMultipleYears)
        {
            ChartSeries = [];
            TableRows.Clear();
            SeriesToggles.Clear();
            ChartCaption = "Save another year to compare income, outgoing, categories, and item costs.";
            return;
        }

        var series = BuildSeries();
        RebuildSeriesToggles(series);
        var visible = FilterVisible(series);
        ChartSeries = ToChartSeries(visible);
        RebuildTable(visible);
        ChartCaption = BuildCaption();
    }

    public void ShowScope(string scopeId, string? categoryId = null, string? itemName = null)
    {
        if (!string.IsNullOrWhiteSpace(scopeId))
        {
            _scopeId = scopeId;
        }

        if (!string.IsNullOrWhiteSpace(categoryId))
        {
            _selectedCategoryId = categoryId;
        }

        if (!string.IsNullOrWhiteSpace(itemName))
        {
            _selectedItemName = itemName;
        }

        Refresh();
    }

    private void SelectScope(object? parameter)
    {
        if (parameter is string scopeId && !string.IsNullOrWhiteSpace(scopeId))
        {
            _scopeId = scopeId;
            Refresh();
        }
    }

    private void SelectCategory(object? parameter)
    {
        if (parameter is string categoryId && !string.IsNullOrWhiteSpace(categoryId))
        {
            _selectedCategoryId = categoryId;
            Refresh();
        }
    }

    private void SelectItem(object? parameter)
    {
        if (parameter is string itemName && !string.IsNullOrWhiteSpace(itemName))
        {
            _selectedItemName = itemName;
            Refresh();
        }
    }

    private void ToggleSeries(object? parameter)
    {
        if (parameter is not string seriesId || string.IsNullOrWhiteSpace(seriesId))
        {
            return;
        }

        var currentlyVisible = !_seriesVisibility.TryGetValue(seriesId, out var visible) || visible;
        _seriesVisibility[seriesId] = !currentlyVisible;
        Refresh();
    }

    private IReadOnlyList<TrendSeries> BuildSeries()
    {
        if (string.Equals(_scopeId, CategoriesScopeId, StringComparison.Ordinal))
        {
            return BudgetHistoryAnalyzer.BuildCategories(_archive);
        }

        if (string.Equals(_scopeId, SubcategoriesScopeId, StringComparison.Ordinal))
        {
            return BudgetHistoryAnalyzer.BuildSubcategories(_archive, _selectedCategoryId);
        }

        if (string.Equals(_scopeId, ItemScopeId, StringComparison.Ordinal))
        {
            return [BudgetHistoryAnalyzer.BuildItem(_archive, _selectedCategoryId, _selectedItemName)];
        }

        return BudgetHistoryAnalyzer.BuildOverview(_archive);
    }

    private List<TrendSeries> FilterVisible(IReadOnlyList<TrendSeries> series)
    {
        var visible = new List<TrendSeries>(series.Count);
        for (var i = 0; i < series.Count; i++)
        {
            if (!_seriesVisibility.TryGetValue(series[i].Id, out var isVisible) || isVisible)
            {
                visible.Add(series[i]);
            }
        }

        return visible;
    }

    private void RebuildSeriesToggles(IReadOnlyList<TrendSeries> series)
    {
        SeriesToggles.Clear();
        if (!ShowSeriesToggles)
        {
            return;
        }

        for (var i = 0; i < series.Count; i++)
        {
            var item = series[i];
            var toggle = new HistorySeriesToggleViewModel(item.Id, item.Name, item.ColorHex, ToggleSeriesCommand)
            {
                IsVisible = !_seriesVisibility.TryGetValue(item.Id, out var visible) || visible
            };
            SeriesToggles.Add(toggle);
        }
    }

    private void RebuildTable(IReadOnlyList<TrendSeries> series)
    {
        TableRows.Clear();
        for (var i = 0; i < series.Count; i++)
        {
            var item = series[i];
            var yearAmounts = new List<HistoryYearAmountViewModel>(item.Points.Count);
            for (var p = 0; p < item.Points.Count; p++)
            {
                yearAmounts.Add(new HistoryYearAmountViewModel(item.Points[p].Year, MoneyMath.Format(item.Points[p].Amount)));
            }

            var changes = BudgetHistoryAnalyzer.YearOverYear(item);
            var yearOverYear = new List<HistoryChangeViewModel>(changes.Count);
            for (var c = 0; c < changes.Count; c++)
            {
                yearOverYear.Add(new HistoryChangeViewModel(
                    changes[c].FromYear + " to " + changes[c].ToYear,
                    changes[c].DollarText,
                    changes[c].PercentText));
            }

            var span = BudgetHistoryAnalyzer.FullSpan(item);
            TableRows.Add(new HistoryTableRowViewModel(
                item.Name,
                item.ColorHex,
                yearAmounts,
                yearOverYear,
                span?.DollarText ?? "—",
                span?.PercentText ?? "—"));
        }
    }

    private static IReadOnlyList<TrendChartSeries> ToChartSeries(IReadOnlyList<TrendSeries> series)
    {
        var chart = new List<TrendChartSeries>(series.Count);
        for (var i = 0; i < series.Count; i++)
        {
            var points = new List<TrendChartPoint>(series[i].Points.Count);
            for (var p = 0; p < series[i].Points.Count; p++)
            {
                points.Add(new TrendChartPoint(series[i].Points[p].Year, series[i].Points[p].Amount));
            }

            chart.Add(new TrendChartSeries(series[i].Name, series[i].ColorHex, points));
        }

        return chart;
    }

    private void RebuildScopeSelection()
    {
        for (var i = 0; i < ScopeOptions.Count; i++)
        {
            ScopeOptions[i].IsSelected = string.Equals(ScopeOptions[i].Id, _scopeId, StringComparison.Ordinal);
        }
    }

    private void RebuildCategoryOptions()
    {
        CategoryOptions.Clear();
        AddCategoryOption(SampleBudget.IncomeId, "Income");
        AddCategoryOption(SampleBudget.LivingExpensesId, "Living Expenses");
        AddCategoryOption(SampleBudget.DebtId, "Debt");
        AddCategoryOption(SampleBudget.SavingsId, "Savings");
        AddCategoryOption(SampleBudget.CharityId, "Charity");
        AddCategoryOption(SampleBudget.EntertainmentId, "Entertainment");

        var found = false;
        for (var i = 0; i < CategoryOptions.Count; i++)
        {
            CategoryOptions[i].IsSelected = string.Equals(CategoryOptions[i].Id, _selectedCategoryId, StringComparison.Ordinal);
            found |= CategoryOptions[i].IsSelected;
        }

        if (!found && CategoryOptions.Count > 0)
        {
            _selectedCategoryId = CategoryOptions[0].Id;
            CategoryOptions[0].IsSelected = true;
        }
    }

    private void AddCategoryOption(string id, string name)
        => CategoryOptions.Add(new HistoryChoiceViewModel(id, name, SelectCategoryCommand));

    private void RebuildItemOptions()
    {
        ItemOptions.Clear();
        var names = BudgetHistoryAnalyzer.CollectItemNames(_archive, _selectedCategoryId);
        var found = false;
        for (var i = 0; i < names.Count; i++)
        {
            var selected = string.Equals(names[i], _selectedItemName, StringComparison.OrdinalIgnoreCase);
            found |= selected;
            ItemOptions.Add(new HistoryChoiceViewModel(names[i], names[i], SelectItemCommand) { IsSelected = selected });
        }

        if (!found && ItemOptions.Count > 0)
        {
            _selectedItemName = ItemOptions[0].Id;
            ItemOptions[0].IsSelected = true;
        }

        HistoryChoiceViewModel? selectedItem = null;
        for (var i = 0; i < ItemOptions.Count; i++)
        {
            if (ItemOptions[i].IsSelected)
            {
                selectedItem = ItemOptions[i];
                break;
            }
        }

        _selectedItem = selectedItem;
        OnPropertyChanged(nameof(SelectedItem));
    }

    private string BuildCaption()
    {
        if (string.Equals(_scopeId, CategoriesScopeId, StringComparison.Ordinal))
        {
            return "Yearly totals for all six categories. Toggle a series to focus the chart.";
        }

        if (string.Equals(_scopeId, SubcategoriesScopeId, StringComparison.Ordinal))
        {
            return "Subcategory yearly totals for the selected category.";
        }

        if (string.Equals(_scopeId, ItemScopeId, StringComparison.Ordinal))
        {
            return "Yearly cost of " + _selectedItemName + ".";
        }

        return "Total Income, Total Outgoing, and Total Remaining across saved years.";
    }
}
