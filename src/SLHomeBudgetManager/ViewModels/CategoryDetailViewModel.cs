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
    private string _subtotalWeeklyText = string.Empty;
    private string _subtotalMonthlyText = string.Empty;
    private string _subtotalYearlyText = string.Empty;
    private string _subtotalFortnightlyText = string.Empty;
    private string _itemCountText = string.Empty;
    private string? _pendingDeleteItemId;
    private string _pendingDeleteName = string.Empty;
    private bool _subcategoriesEnabled;
    private bool _hasSubcategories;
    private bool _isFlatList;
    private bool _canManageSubcategories;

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
        if (!string.IsNullOrWhiteSpace(focusSubcategoryId))
        {
            _searchText = string.Empty;
        }

        Title = category.Name;
        Breadcrumb = "Dashboard  /  " + category.Name;
        NameColumnHeader = category.IsIncome ? "Source" : "Item";
        AccentBrush = Brush.Parse(category.AccentHex);
        TitleBarBrush = Brush.Parse(category.TitleBarHex);
        SoftFillBrush = Brush.Parse(category.SoftFillHex);
        SearchPlaceholder = category.IsIncome ? "Filter income sources" : "Filter items";
        GoBackCommand = new RelayCommand(GoBack);
        AddItemCommand = new RelayCommand(_ => BeginAdd(), _ => CanAddItem);
        EditItemCommand = new RelayCommand(BeginEdit);
        RequestDeleteCommand = new RelayCommand(RequestDelete);
        ConfirmDeleteCommand = new RelayCommand(ConfirmDelete);
        CancelDeleteCommand = new RelayCommand(CancelDelete);
        ManageSubcategoriesCommand = new RelayCommand(BeginManageSubcategories);
        ToggleSubcategoriesCommand = new RelayCommand(ToggleSubcategories);
        ApplySubcategoryMode();
        Editor = new ItemEditorViewModel(SaveEditor, CancelEditor);
        Editor.PropertyChanged += OnEditorPropertyChanged;
        Manager = new SubcategoryManagerViewModel(category, OnSubcategoriesChanged, OnManagerClosed);
        Refresh();
    }

    public string Title { get; }

    public string Breadcrumb { get; }

    public string NameColumnHeader { get; }

    public IBrush AccentBrush { get; }

    public IBrush TitleBarBrush { get; }

    public IBrush SoftFillBrush { get; }

    public bool SubcategoriesEnabled
    {
        get => _subcategoriesEnabled;
        private set => SetProperty(ref _subcategoriesEnabled, value);
    }

    public bool HasSubcategories
    {
        get => _hasSubcategories;
        private set => SetProperty(ref _hasSubcategories, value);
    }

    public bool IsFlatList
    {
        get => _isFlatList;
        private set => SetProperty(ref _isFlatList, value);
    }

    public bool CanManageSubcategories
    {
        get => _canManageSubcategories;
        private set => SetProperty(ref _canManageSubcategories, value);
    }

    public string SearchPlaceholder { get; }

    public string? FocusSubcategoryId { get; }

    public ItemEditorViewModel Editor { get; }

    public SubcategoryManagerViewModel Manager { get; }

    public ObservableCollection<SubcategorySectionViewModel> VisibleSections { get; } = [];

    public ObservableCollection<BudgetLineViewModel> VisibleLines { get; } = [];

    public ICommand GoBackCommand { get; }

    public ICommand AddItemCommand { get; }

    public ICommand EditItemCommand { get; }

    public ICommand RequestDeleteCommand { get; }

    public ICommand ConfirmDeleteCommand { get; }

    public ICommand CancelDeleteCommand { get; }

    public ICommand ManageSubcategoriesCommand { get; }

    public ICommand ToggleSubcategoriesCommand { get; }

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

    public bool CanAddItem => !(Editor.IsOpen && !Editor.IsEditing);

    public bool IsDeleteConfirmVisible => !string.IsNullOrWhiteSpace(_pendingDeleteItemId);

    public string DeleteConfirmText
        => string.IsNullOrWhiteSpace(_pendingDeleteName)
            ? "Delete this item?"
            : "Delete \"" + _pendingDeleteName + "\"?";

    public void Refresh()
    {
        ApplySubcategoryMode();
        SubtotalWeeklyText = MoneyMath.Format(_category.WeeklyAmount);
        SubtotalMonthlyText = MoneyMath.Format(_category.MonthlyAmount);
        SubtotalYearlyText = MoneyMath.Format(_category.YearlyAmount);
        SubtotalFortnightlyText = MoneyMath.Format(_category.FortnightlyAmount);
        ItemCountText = _category.ItemCount == 1 ? "1 item" : _category.ItemCount + " items";
        RebuildVisibleRows();
    }

    public void SetSubcategoriesEnabled(bool enabled)
    {
        if (_category.SubcategoriesEnabled == enabled)
        {
            ApplySubcategoryMode();
            RebuildVisibleRows();
            return;
        }

        _category.SetSubcategoriesEnabled(enabled);
        if (!enabled)
        {
            Manager.Close();
            if (Editor.IsOpen)
            {
                Editor.RefreshSubcategories(_category);
            }
        }

        ApplySubcategoryMode();
        _onBudgetChanged();
        Refresh();
        StatusMessage = enabled
            ? "Subcategories are on. Items keep their saved groups."
            : "Subcategories are off. Group assignments stay saved.";
    }

    public void BeginAdd()
    {
        CancelDelete();
        Manager.Close();
        Editor.OpenAdd(_category);
        StatusMessage = "Enter the new item details, then save.";
        RaiseAddItemState();
    }

    public void BeginManageSubcategories()
    {
        if (!CanManageSubcategories)
        {
            return;
        }

        CancelDelete();
        Editor.Close();
        Manager.Open();
        StatusMessage = "Add, rename, recolour, or delete unused subcategories.";
    }

    public void ClearSearchFilter()
    {
        if (!string.IsNullOrEmpty(SearchText))
        {
            SearchText = string.Empty;
        }
    }

    public SubcategorySectionViewModel? FindVisibleSection(string subcategoryId)
    {
        for (var i = 0; i < VisibleSections.Count; i++)
        {
            if (string.Equals(VisibleSections[i].Id, subcategoryId, StringComparison.Ordinal))
            {
                return VisibleSections[i];
            }
        }

        return null;
    }

    public void SetPulseHighlight(string? subcategoryId, bool highlighted)
    {
        for (var i = 0; i < VisibleSections.Count; i++)
        {
            var match = subcategoryId is not null
                && string.Equals(VisibleSections[i].Id, subcategoryId, StringComparison.Ordinal);
            VisibleSections[i].IsPulseHighlighted = highlighted && match;
        }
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
        Manager.Close();
        Editor.OpenEdit(_category, item, subcategory?.Id ?? item.SubcategoryId);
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
        Manager.Close();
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
        RaiseAddItemState();
    }

    private void CancelEditor()
    {
        Editor.Close();
        StatusMessage = "Add, edit, or delete items. Changes save automatically.";
        RaiseAddItemState();
    }

    private void OnEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ItemEditorViewModel.IsOpen) or nameof(ItemEditorViewModel.IsEditing))
        {
            RaiseAddItemState();
        }
    }

    private void RaiseAddItemState()
    {
        OnPropertyChanged(nameof(CanAddItem));
        if (AddItemCommand is RelayCommand relay)
        {
            relay.RaiseCanExecuteChanged();
        }
    }

    private void OnSubcategoriesChanged()
    {
        _onBudgetChanged();
        Refresh();
        if (Editor.IsOpen)
        {
            Editor.RefreshSubcategories(_category);
        }

        StatusMessage = "Subcategories updated. Changes save automatically.";
    }

    private void OnManagerClosed()
    {
        StatusMessage = "Add, edit, or delete items. Changes save automatically.";
    }

    private void GoBack() => _goBack();

    private void ToggleSubcategories(object? parameter) => SetSubcategoriesEnabled(!_category.SubcategoriesEnabled);

    private void ApplySubcategoryMode()
    {
        SubcategoriesEnabled = _category.SubcategoriesEnabled;
        HasSubcategories = _category.SubcategoriesEnabled;
        IsFlatList = !_category.SubcategoriesEnabled;
        CanManageSubcategories = _category.SubcategoriesEnabled;
    }

    private void RebuildVisibleRows()
    {
        var query = SearchText.Trim();
        VisibleSections.Clear();
        VisibleLines.Clear();

        if (_category.SubcategoriesEnabled)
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

            if (_category.Items.Count > 0)
            {
                var uncategorizedLines = FilterItems(
                    _category.Items,
                    BudgetCategory.UncategorizedFillHex,
                    query,
                    BudgetCategory.UncategorizedName,
                    BudgetCategory.UncategorizedId);
                if (uncategorizedLines.Count > 0 || query.Length == 0)
                {
                    VisibleSections.Add(CreateUncategorizedSection(uncategorizedLines));
                }
            }

            ApplyPendingDeleteHighlight();
            return;
        }

        var flatItems = _category.CollectItems();
        var flat = FilterItems(flatItems, fillHex: null, query, categoryName: null, subcategoryId: null);
        for (var i = 0; i < flat.Count; i++)
        {
            VisibleLines.Add(flat[i]);
        }

        ApplyPendingDeleteHighlight();
    }

    private SubcategorySectionViewModel CreateUncategorizedSection(IReadOnlyList<BudgetLineViewModel> lines)
    {
        decimal yearly = 0m;
        for (var i = 0; i < _category.Items.Count; i++)
        {
            yearly += _category.Items[i].YearlyAmount;
        }

        return new SubcategorySectionViewModel(
            BudgetCategory.UncategorizedId,
            BudgetCategory.UncategorizedName,
            BudgetCategory.UncategorizedFillHex,
            BudgetCategory.UncategorizedAccentHex,
            yearly,
            _category.Items.Count,
            lines);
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

        if (_category.SubcategoriesEnabled)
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
