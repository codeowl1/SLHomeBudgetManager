using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class CategoryDetailViewModel : ViewModelBase
{
    private readonly BudgetCategory _category;
    private readonly Action _goBack;
    private readonly Action _onBudgetChanged;
    private string _searchText = string.Empty;
    private string _statusMessage = "Add, edit, or delete items. Changes save automatically.";
    private bool _highlightWeekly = true;
    private bool _highlightMonthly;
    private bool _highlightYearly;
    private string _subtotalWeeklyText = string.Empty;
    private string _subtotalMonthlyText = string.Empty;
    private string _subtotalYearlyText = string.Empty;
    private string _subtotalFortnightlyText = string.Empty;
    private string _itemCountText = string.Empty;
    private string? _pendingDeleteItemId;
    private string _pendingDeleteName = string.Empty;

    public CategoryDetailViewModel(
        BudgetCategory category,
        Action goBack,
        Action onBudgetChanged,
        string? focusSubcategoryId = null)
    {
        _category = category;
        _goBack = goBack;
        _onBudgetChanged = onBudgetChanged;
        FocusSubcategoryId = focusSubcategoryId;
        Title = category.Name;
        Breadcrumb = "Dashboard  /  " + category.Name;
        NameColumnHeader = category.IsIncome ? "Source" : "Item";
        AccentBrush = Brush.Parse(category.AccentHex);
        TitleBarBrush = Brush.Parse(category.TitleBarHex);
        SoftFillBrush = Brush.Parse(category.SoftFillHex);
        HasSubcategories = category.HasSubcategories;
        IsFlatList = !category.HasSubcategories;
        SearchPlaceholder = category.IsIncome ? "Filter income sources" : "Filter items";
        GoBackCommand = new RelayCommand(GoBack);
        AddItemCommand = new RelayCommand(BeginAdd);
        SelectPeriodCommand = new RelayCommand(SelectPeriod);
        EditItemCommand = new RelayCommand(BeginEdit);
        RequestDeleteCommand = new RelayCommand(RequestDelete);
        ConfirmDeleteCommand = new RelayCommand(ConfirmDelete);
        CancelDeleteCommand = new RelayCommand(CancelDelete);
        Editor = new ItemEditorViewModel(SaveEditor, CancelEditor);
        Refresh();
    }

    public string Title { get; }

    public string Breadcrumb { get; }

    public string NameColumnHeader { get; }

    public IBrush AccentBrush { get; }

    public IBrush TitleBarBrush { get; }

    public IBrush SoftFillBrush { get; }

    public bool HasSubcategories { get; }

    public bool IsFlatList { get; }

    public string SearchPlaceholder { get; }

    public string? FocusSubcategoryId { get; }

    public ItemEditorViewModel Editor { get; }

    public ObservableCollection<SubcategorySectionViewModel> VisibleSections { get; } = [];

    public ObservableCollection<BudgetLineViewModel> VisibleLines { get; } = [];

    public ICommand GoBackCommand { get; }

    public ICommand AddItemCommand { get; }

    public ICommand SelectPeriodCommand { get; }

    public ICommand EditItemCommand { get; }

    public ICommand RequestDeleteCommand { get; }

    public ICommand ConfirmDeleteCommand { get; }

    public ICommand CancelDeleteCommand { get; }

    public string SubtotalWeeklyText
    {
        get => _subtotalWeeklyText;
        private set => SetProperty(ref _subtotalWeeklyText, value);
    }

    public string SubtotalMonthlyText
    {
        get => _subtotalMonthlyText;
        private set => SetProperty(ref _subtotalMonthlyText, value);
    }

    public string SubtotalYearlyText
    {
        get => _subtotalYearlyText;
        private set => SetProperty(ref _subtotalYearlyText, value);
    }

    public string SubtotalFortnightlyText
    {
        get => _subtotalFortnightlyText;
        private set => SetProperty(ref _subtotalFortnightlyText, value);
    }

    public string ItemCountText
    {
        get => _itemCountText;
        private set => SetProperty(ref _itemCountText, value);
    }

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

    public bool IsDeleteConfirmVisible => !string.IsNullOrWhiteSpace(_pendingDeleteItemId);

    public string DeleteConfirmText
        => string.IsNullOrWhiteSpace(_pendingDeleteName)
            ? "Delete this item?"
            : "Delete \"" + _pendingDeleteName + "\"?";

    public void Refresh()
    {
        SubtotalWeeklyText = MoneyMath.Format(_category.WeeklyAmount);
        SubtotalMonthlyText = MoneyMath.Format(_category.MonthlyAmount);
        SubtotalYearlyText = MoneyMath.Format(_category.YearlyAmount);
        SubtotalFortnightlyText = MoneyMath.Format(_category.FortnightlyAmount);
        ItemCountText = _category.ItemCount == 1 ? "1 item" : _category.ItemCount + " items";
        RebuildVisibleRows();
    }

    public void BeginAdd()
    {
        CancelDelete();
        Editor.OpenAdd(_category);
        StatusMessage = "Enter the new item details, then save.";
    }

    private void BeginEdit(object? parameter)
    {
        if (parameter is not string itemId)
        {
            return;
        }

        var item = _category.FindItem(itemId, out var subcategory);
        if (item is null)
        {
            return;
        }

        CancelDelete();
        Editor.OpenEdit(_category, item, subcategory?.Id);
        StatusMessage = "Update the item details, then save.";
    }

    private void RequestDelete(object? parameter)
    {
        if (parameter is not string itemId)
        {
            return;
        }

        var item = _category.FindItem(itemId, out _);
        if (item is null)
        {
            return;
        }

        Editor.Close();
        _pendingDeleteItemId = item.Id;
        _pendingDeleteName = item.Name;
        OnPropertyChanged(nameof(IsDeleteConfirmVisible));
        OnPropertyChanged(nameof(DeleteConfirmText));
        StatusMessage = "Confirm delete to remove this item.";
        RebuildVisibleRows();
    }

    private void ConfirmDelete()
    {
        if (string.IsNullOrWhiteSpace(_pendingDeleteItemId))
        {
            return;
        }

        var name = _pendingDeleteName;
        if (_category.RemoveItem(_pendingDeleteItemId))
        {
            CancelDelete();
            _onBudgetChanged();
            Refresh();
            StatusMessage = "Deleted \"" + name + "\".";
        }
    }

    private void CancelDelete()
    {
        if (_pendingDeleteItemId is null && string.IsNullOrEmpty(_pendingDeleteName))
        {
            return;
        }

        _pendingDeleteItemId = null;
        _pendingDeleteName = string.Empty;
        OnPropertyChanged(nameof(IsDeleteConfirmVisible));
        OnPropertyChanged(nameof(DeleteConfirmText));
        RebuildVisibleRows();
    }

    private void SaveEditor()
    {
        if (!Editor.TryGetValues(out var name, out var amount, out var period, out var subcategoryId))
        {
            return;
        }

        if (Editor.IsEditing && Editor.ItemId is not null)
        {
            if (!_category.UpdateItem(Editor.ItemId, name, amount, period, subcategoryId))
            {
                StatusMessage = "Could not update that item.";
                return;
            }

            StatusMessage = "Updated \"" + name + "\".";
        }
        else
        {
            _category.AddItem(BudgetItem.FromInput(name, amount, period), subcategoryId);
            StatusMessage = "Added \"" + name + "\".";
        }

        Editor.Close();
        _onBudgetChanged();
        Refresh();
    }

    private void CancelEditor()
    {
        Editor.Close();
        StatusMessage = "Add, edit, or delete items. Changes save automatically.";
    }

    private void GoBack() => _goBack();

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
                var lines = FilterItems(subcategory.Items, subcategory.FillHex, query, subcategory.Name, subcategory.Id);
                if (lines.Count == 0 && query.Length > 0)
                {
                    continue;
                }

                VisibleSections.Add(new SubcategorySectionViewModel(subcategory, lines));
            }

            ApplyPendingDeleteHighlight();
            return;
        }

        var flat = FilterItems(_category.Items, fillHex: null, query, categoryName: null, subcategoryId: null);
        for (var i = 0; i < flat.Count; i++)
        {
            VisibleLines.Add(flat[i]);
        }

        ApplyPendingDeleteHighlight();
    }

    private List<BudgetLineViewModel> FilterItems(
        IReadOnlyList<BudgetItem> items,
        string? fillHex,
        string query,
        string? categoryName,
        string? subcategoryId)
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
                lines.Add(new BudgetLineViewModel(
                    item,
                    EditItemCommand,
                    RequestDeleteCommand,
                    fillHex,
                    subcategoryId));
            }
        }

        return lines;
    }

    private void ApplyPendingDeleteHighlight()
    {
        if (string.IsNullOrWhiteSpace(_pendingDeleteItemId))
        {
            return;
        }

        if (_category.HasSubcategories)
        {
            for (var s = 0; s < VisibleSections.Count; s++)
            {
                var lines = VisibleSections[s].Lines;
                for (var i = 0; i < lines.Count; i++)
                {
                    lines[i].IsPendingDelete = string.Equals(lines[i].Id, _pendingDeleteItemId, StringComparison.Ordinal);
                }
            }

            return;
        }

        for (var i = 0; i < VisibleLines.Count; i++)
        {
            VisibleLines[i].IsPendingDelete = string.Equals(VisibleLines[i].Id, _pendingDeleteItemId, StringComparison.Ordinal);
        }
    }
}
