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
    private readonly Func<Action, bool>? _tryLeaveUnsaved;
    private readonly Func<bool> _shouldShowBulkAssignHint;
    private readonly Action _hideBulkAssignHintForever;
    private string _searchText = string.Empty;
    private string _statusMessage = "Add, edit, or delete items. Changes save automatically.";
    private string _subtotalWeeklyText = string.Empty;
    private string _subtotalMonthlyText = string.Empty;
    private string _subtotalYearlyText = string.Empty;
    private string _subtotalFortnightlyText = string.Empty;
    private string _itemCountText = string.Empty;
    private string? _pendingDeleteItemId;
    private string _pendingDeleteName = string.Empty;
    private bool _deleteAndAdvance;
    private bool _subcategoriesEnabled;
    private bool _hasSubcategories;
    private bool _isFlatList;
    private bool _canManageSubcategories;
    private bool _isSelectMode;
    private bool _isAssignMenuOpen;
    private bool _isBulkAssignHintVisible;
    private int _selectedCount;
    private readonly HashSet<string> _selectedItemIds = new(StringComparer.Ordinal);

    public CategoryDetailViewModel(
        BudgetCategory category,
        Action goBack,
        Action onBudgetChanged,
        string? focusSubcategoryId = null,
        Func<Action, bool>? tryLeaveUnsaved = null,
        Func<bool>? shouldShowBulkAssignHint = null,
        Action? hideBulkAssignHintForever = null)
    {
        _category = category;
        _goBack = goBack;
        _onBudgetChanged = onBudgetChanged;
        _tryLeaveUnsaved = tryLeaveUnsaved;
        _shouldShowBulkAssignHint = shouldShowBulkAssignHint ?? (() => true);
        _hideBulkAssignHintForever = hideBulkAssignHintForever ?? (() => { });
        FocusSubcategoryId = focusSubcategoryId;
        if (!string.IsNullOrWhiteSpace(focusSubcategoryId))
        {
            _searchText = string.Empty;
        }

        CategoryId = category.Id;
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
        PreviousItemCommand = new RelayCommand(_ => MoveEditedItem(-1), _ => CanGoToPreviousItem);
        NextItemCommand = new RelayCommand(_ => MoveEditedItem(1), _ => CanGoToNextItem);
        RequestDeleteCommand = new RelayCommand(RequestDelete);
        DeleteAndNextCommand = new RelayCommand(_ => RequestDeleteAndNext(), _ => ShowDeleteAndNext);
        ConfirmDeleteCommand = new RelayCommand(ConfirmDelete);
        CancelDeleteCommand = new RelayCommand(CancelDelete);
        ManageSubcategoriesCommand = new RelayCommand(_ => BeginManageSubcategories(), _ => IsManageSubcategoriesEnabled);
        ToggleSubcategoriesCommand = new RelayCommand(_ => ToggleSubcategories(null), _ => CanToggleSubcategories);
        ToggleSelectModeCommand = new RelayCommand(_ => ToggleSelectMode(null), _ => CanUseBulkAssign);
        ToggleItemSelectCommand = new RelayCommand(ToggleItemSelect);
        ToggleSectionSelectCommand = new RelayCommand(ToggleSectionSelect);
        ToggleAssignMenuCommand = new RelayCommand(ToggleAssignMenu);
        AssignSelectedCommand = new RelayCommand(AssignSelected);
        CancelSelectCommand = new RelayCommand(ExitSelectMode);
        DoneSelectCommand = new RelayCommand(ExitSelectMode);
        DontShowBulkAssignHintAgainCommand = new RelayCommand(HideBulkAssignHintForever);
        Editor = new ItemEditorViewModel(SaveEditor, CancelEditor);
        Editor.PropertyChanged += OnEditorPropertyChanged;
        Manager = new SubcategoryManagerViewModel(category, OnSubcategoriesChanged, OnManagerClosed, TryLeaveUnsaved);
        Manager.PropertyChanged += OnManagerPropertyChanged;
        ApplySubcategoryMode();
        Refresh();
    }

    public string CategoryId { get; }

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

    public bool CanBulkSelect => SubcategoriesEnabled;

    public bool CanUseBulkAssign => SubcategoriesEnabled;

    public bool CanToggleSubcategories => !_isSelectMode;

    public bool IsManageSubcategoriesEnabled => CanManageSubcategories && !_isSelectMode;

    public bool IsSelectMode
    {
        get => _isSelectMode;
        private set
        {
            if (SetProperty(ref _isSelectMode, value))
            {
                OnPropertyChanged(nameof(ShowStatusBar));
                OnPropertyChanged(nameof(HasSelection));
                RaiseToolbarState();
            }
        }
    }

    public bool IsBulkAssignHintVisible
    {
        get => _isBulkAssignHintVisible;
        private set => SetProperty(ref _isBulkAssignHintVisible, value);
    }

    public bool ShowStatusBar => !_isSelectMode;

    public bool IsAssignMenuOpen
    {
        get => _isAssignMenuOpen;
        private set => SetProperty(ref _isAssignMenuOpen, value);
    }

    public int SelectedCount
    {
        get => _selectedCount;
        private set
        {
            if (SetProperty(ref _selectedCount, value))
            {
                OnPropertyChanged(nameof(SelectedCountText));
                OnPropertyChanged(nameof(HasSelection));
            }
        }
    }

    public string SelectedCountText
        => SelectedCount == 1 ? "1 selected" : SelectedCount + " selected";

    public bool HasSelection => SelectedCount > 0;

    public string SearchPlaceholder { get; }

    public string? FocusSubcategoryId { get; }

    public ItemEditorViewModel Editor { get; }

    public SubcategoryManagerViewModel Manager { get; }

    public ObservableCollection<SubcategorySectionViewModel> VisibleSections { get; } = [];

    public ObservableCollection<BudgetLineViewModel> VisibleLines { get; } = [];

    public ObservableCollection<BulkAssignOptionViewModel> AssignOptions { get; } = [];

    public ICommand GoBackCommand { get; }

    public ICommand AddItemCommand { get; }

    public ICommand EditItemCommand { get; }

    public ICommand PreviousItemCommand { get; }

    public ICommand NextItemCommand { get; }

    public bool ShowEditNavigation => Editor.IsOpen && Editor.IsEditing;

    public bool CanGoToPreviousItem => ShowEditNavigation && FindDisplayedItemIndex(Editor.ItemId) > 0;

    public bool CanGoToNextItem
    {
        get
        {
            var index = FindDisplayedItemIndex(Editor.ItemId);
            return ShowEditNavigation && index >= 0 && index < CountDisplayedItems() - 1;
        }
    }

    public ICommand RequestDeleteCommand { get; }

    public ICommand DeleteAndNextCommand { get; }

    public bool ShowDeleteAndNext => Editor.IsOpen && Editor.IsEditing;

    public string DeleteAndNextLabel
    {
        get
        {
            var index = FindDisplayedItemIndex(Editor.ItemId);
            return index >= 0 && index < CountDisplayedItems() - 1 ? "Delete & next" : "Delete";
        }
    }

    public ICommand ConfirmDeleteCommand { get; }

    public ICommand CancelDeleteCommand { get; }

    public ICommand ManageSubcategoriesCommand { get; }

    public ICommand ToggleSubcategoriesCommand { get; }

    public ICommand ToggleSelectModeCommand { get; }

    public ICommand ToggleItemSelectCommand { get; }

    public ICommand ToggleSectionSelectCommand { get; }

    public ICommand ToggleAssignMenuCommand { get; }

    public ICommand AssignSelectedCommand { get; }

    public ICommand CancelSelectCommand { get; }

    public ICommand DoneSelectCommand { get; }

    public ICommand DontShowBulkAssignHintAgainCommand { get; }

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
                RaiseEditNavigation();
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool CanAddItem => !(Editor.IsOpen && !Editor.IsEditing) && !_isSelectMode;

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
        if (_isSelectMode)
        {
            return;
        }

        if (_category.SubcategoriesEnabled == enabled)
        {
            ApplySubcategoryMode();
            RebuildVisibleRows();
            return;
        }

        if (!TryLeaveUnsaved(() => SetSubcategoriesEnabled(enabled)))
        {
            return;
        }

        _category.SetSubcategoriesEnabled(enabled);
        if (!enabled)
        {
            Manager.Close();
            ExitSelectMode();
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
        if (_isSelectMode)
        {
            return;
        }

        if (!TryLeaveUnsaved(BeginAdd))
        {
            return;
        }

        CancelDelete();
        Manager.Close();
        Editor.OpenAdd(_category);
        StatusMessage = "Enter the new item details, then save.";
        RaiseAddItemState();
        RaiseToolbarState();
    }

    public void BeginManageSubcategories()
    {
        if (!IsManageSubcategoriesEnabled)
        {
            return;
        }

        if (!TryLeaveUnsaved(BeginManageSubcategories))
        {
            return;
        }

        CancelDelete();
        Editor.Close();
        Manager.Open();
        StatusMessage = "Add, rename, recolour, or delete unused subcategories.";
        RaiseToolbarState();
    }

    public void EnterSelectMode()
    {
        if (!CanUseBulkAssign || _isSelectMode)
        {
            return;
        }

        if (!TryLeaveUnsaved(EnterSelectMode))
        {
            return;
        }

        CancelDelete();
        Editor.Close();
        Manager.Close();
        _selectedItemIds.Clear();
        IsAssignMenuOpen = false;
        IsSelectMode = true;
        RebuildAssignOptions();
        RebuildVisibleRows();
        RefreshSelectionState();
        StatusMessage = "Tick items, then assign them in bulk.";
        IsBulkAssignHintVisible = _shouldShowBulkAssignHint();
        RaiseToolbarState();
    }

    public void ExitSelectMode()
    {
        if (!_isSelectMode && _selectedItemIds.Count == 0 && !_isAssignMenuOpen)
        {
            return;
        }

        _selectedItemIds.Clear();
        IsAssignMenuOpen = false;
        IsBulkAssignHintVisible = false;
        IsSelectMode = false;
        RebuildVisibleRows();
        RefreshSelectionState();
        StatusMessage = "Add, edit, or delete items. Changes save automatically.";
        RaiseToolbarState();
    }

    public void CloseAssignMenu()
    {
        IsAssignMenuOpen = false;
    }

    public void DismissBulkAssignHint()
    {
        IsBulkAssignHintVisible = false;
    }

    public void HideBulkAssignHintForever()
    {
        _hideBulkAssignHintForever();
        DismissBulkAssignHint();
    }

    public bool HandleEscape()
    {
        if (_isBulkAssignHintVisible)
        {
            DismissBulkAssignHint();
            return true;
        }

        if (_isAssignMenuOpen)
        {
            CloseAssignMenu();
            return true;
        }

        if (_isSelectMode)
        {
            ExitSelectMode();
            return true;
        }

        return false;
    }

    public void OpenAssignMenu()
    {
        if (!_isSelectMode || SelectedCount == 0)
        {
            return;
        }

        RebuildAssignOptions();
        IsAssignMenuOpen = true;
    }

    public void SetItemSelected(string itemId, bool selected)
    {
        if (selected)
        {
            _selectedItemIds.Add(itemId);
        }
        else
        {
            _selectedItemIds.Remove(itemId);
        }

        ApplySelectionToVisibleRows();
        RefreshSelectionState();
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

        if (_isSelectMode)
        {
            return;
        }

        if (!TryLeaveUnsaved(() => BeginEdit(parameter)))
        {
            return;
        }

        CancelDelete();
        Manager.Close();
        Editor.OpenEdit(_category, item, subcategory?.Id ?? item.SubcategoryId);
        StatusMessage = "Update the item details, then save.";
        RaiseEditNavigation();
    }

    private void RequestDelete(object? parameter)
    {
        if (parameter is not string itemId)
        {
            return;
        }

        var item = _category.FindItem(itemId, out _);
        if (item is null || _isSelectMode)
        {
            return;
        }

        if (!TryLeaveUnsaved(() => RequestDelete(parameter)))
        {
            return;
        }

        Editor.Close();
        Manager.Close();
        _deleteAndAdvance = false;
        _pendingDeleteItemId = item.Id;
        _pendingDeleteName = item.Name;
        OnPropertyChanged(nameof(IsDeleteConfirmVisible));
        OnPropertyChanged(nameof(DeleteConfirmText));
        StatusMessage = "Confirm delete to remove this item.";
        RebuildVisibleRows();
    }

    private void RequestDeleteAndNext()
    {
        if (!Editor.IsOpen || !Editor.IsEditing || string.IsNullOrWhiteSpace(Editor.ItemId) || _isSelectMode)
        {
            return;
        }

        var item = _category.FindItem(Editor.ItemId, out _);
        if (item is null)
        {
            return;
        }

        Manager.Close();
        _deleteAndAdvance = true;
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
        var advance = _deleteAndAdvance;
        var advanceId = advance ? FindAdvanceItemId(_pendingDeleteItemId) : null;
        if (_category.RemoveItem(_pendingDeleteItemId))
        {
            CancelDelete();
            _onBudgetChanged();
            Refresh();
            if (advance)
            {
                OpenItemAfterDelete(advanceId, name);
                return;
            }

            StatusMessage = "Deleted \"" + name + "\".";
        }
    }

    private void CancelDelete()
    {
        if (_pendingDeleteItemId is null && string.IsNullOrEmpty(_pendingDeleteName) && !_deleteAndAdvance)
        {
            return;
        }

        _pendingDeleteItemId = null;
        _pendingDeleteName = string.Empty;
        _deleteAndAdvance = false;
        OnPropertyChanged(nameof(IsDeleteConfirmVisible));
        OnPropertyChanged(nameof(DeleteConfirmText));
        RebuildVisibleRows();
        RaiseEditNavigation();
    }

    private string? FindAdvanceItemId(string deletedItemId)
    {
        var displayed = CollectDisplayedItemIds();
        var index = displayed.IndexOf(deletedItemId);
        if (index < 0)
        {
            return displayed.Count > 0 ? displayed[0] : null;
        }

        return index < displayed.Count - 1 ? displayed[index + 1] : null;
    }

    private void OpenItemAfterDelete(string? advanceId, string deletedName)
    {
        if (!string.IsNullOrWhiteSpace(advanceId))
        {
            var item = _category.FindItem(advanceId, out var subcategory);
            if (item is not null)
            {
                Editor.OpenEdit(_category, item, subcategory?.Id ?? item.SubcategoryId);
                StatusMessage = "Deleted \"" + deletedName + "\".";
                RaiseEditNavigation();
                return;
            }
        }

        Editor.Close();
        StatusMessage = "Deleted \"" + deletedName + "\".";
        RaiseAddItemState();
        RaiseToolbarState();
        RaiseEditNavigation();
    }

    private void SaveEditor()
    {
        if (!TryCommitEditor(closeAfterSave: true))
        {
            return;
        }
    }

    private void CancelEditor()
    {
        Editor.Close();
        StatusMessage = "Add, edit, or delete items. Changes save automatically.";
        RaiseAddItemState();
        RaiseToolbarState();
        RaiseEditNavigation();
    }

    private void MoveEditedItem(int delta)
    {
        if (!Editor.IsOpen || !Editor.IsEditing || Editor.ItemId is null)
        {
            return;
        }

        var displayed = CollectDisplayedItemIds();
        var index = displayed.IndexOf(Editor.ItemId);
        var targetIndex = index + delta;
        if (index < 0 || targetIndex < 0 || targetIndex >= displayed.Count)
        {
            return;
        }

        if (Editor.IsDirty)
        {
            if (!TryCommitEditor(closeAfterSave: false))
            {
                return;
            }

            displayed = CollectDisplayedItemIds();
            index = displayed.IndexOf(Editor.ItemId);
            targetIndex = index + delta;
            if (index < 0 || targetIndex < 0 || targetIndex >= displayed.Count)
            {
                RaiseEditNavigation();
                return;
            }
        }

        var nextId = displayed[targetIndex];
        var item = _category.FindItem(nextId, out var subcategory);
        if (item is null)
        {
            return;
        }

        Editor.OpenEdit(_category, item, subcategory?.Id ?? item.SubcategoryId);
        StatusMessage = "Update the item details, then save.";
        RaiseEditNavigation();
    }

    private bool TryCommitEditor(bool closeAfterSave)
    {
        if (!Editor.TryValidate() || !Editor.TryGetValues(out var name, out var amount, out var period, out var subcategoryId))
        {
            return false;
        }

        if (Editor.IsEditing && Editor.ItemId is not null)
        {
            if (!_category.UpdateItem(Editor.ItemId, name, amount, period, subcategoryId))
            {
                StatusMessage = "Could not update that item.";
                return false;
            }

            StatusMessage = "Updated \"" + name + "\".";
        }
        else
        {
            _category.AddItem(BudgetItem.FromInput(name, amount, period), subcategoryId);
            StatusMessage = "Added \"" + name + "\".";
        }

        if (closeAfterSave)
        {
            Editor.Close();
        }

        _onBudgetChanged();
        Refresh();
        RaiseAddItemState();
        RaiseEditNavigation();
        return true;
    }

    private void OnEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ItemEditorViewModel.IsOpen) or nameof(ItemEditorViewModel.IsEditing))
        {
            RaiseAddItemState();
            RaiseToolbarState();
            RaiseEditNavigation();
        }
    }

    private void RaiseEditNavigation()
    {
        OnPropertyChanged(nameof(ShowEditNavigation));
        OnPropertyChanged(nameof(ShowDeleteAndNext));
        OnPropertyChanged(nameof(DeleteAndNextLabel));
        OnPropertyChanged(nameof(CanGoToPreviousItem));
        OnPropertyChanged(nameof(CanGoToNextItem));
        RaiseCommand(PreviousItemCommand);
        RaiseCommand(NextItemCommand);
        RaiseCommand(DeleteAndNextCommand);
        ApplyEditingHighlight();
    }

    private void ApplyEditingHighlight()
    {
        var editingId = Editor.IsOpen && Editor.IsEditing ? Editor.ItemId : null;
        if (_category.SubcategoriesEnabled)
        {
            for (var s = 0; s < VisibleSections.Count; s++)
            {
                var lines = VisibleSections[s].Lines;
                for (var i = 0; i < lines.Count; i++)
                {
                    lines[i].IsEditing = editingId is not null
                        && string.Equals(lines[i].Id, editingId, StringComparison.Ordinal);
                }
            }

            return;
        }

        for (var i = 0; i < VisibleLines.Count; i++)
        {
            VisibleLines[i].IsEditing = editingId is not null
                && string.Equals(VisibleLines[i].Id, editingId, StringComparison.Ordinal);
        }
    }

    private List<string> CollectDisplayedItemIds()
    {
        var ids = new List<string>();
        if (VisibleLines.Count > 0)
        {
            for (var i = 0; i < VisibleLines.Count; i++)
            {
                ids.Add(VisibleLines[i].Id);
            }

            return ids;
        }

        for (var s = 0; s < VisibleSections.Count; s++)
        {
            var lines = VisibleSections[s].Lines;
            for (var i = 0; i < lines.Count; i++)
            {
                ids.Add(lines[i].Id);
            }
        }

        return ids;
    }

    private int FindDisplayedItemIndex(string? itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return -1;
        }

        return CollectDisplayedItemIds().IndexOf(itemId);
    }

    private int CountDisplayedItems() => CollectDisplayedItemIds().Count;

    private void OnManagerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SubcategoryManagerViewModel.IsOpen)
            or nameof(SubcategoryManagerViewModel.IsAddFormOpen))
        {
            RaiseToolbarState();
        }
    }

    private void RaiseAddItemState()
    {
        OnPropertyChanged(nameof(CanAddItem));
        RaiseCommand(AddItemCommand);
    }

    private void RaiseToolbarState()
    {
        OnPropertyChanged(nameof(CanBulkSelect));
        OnPropertyChanged(nameof(CanUseBulkAssign));
        OnPropertyChanged(nameof(CanToggleSubcategories));
        OnPropertyChanged(nameof(IsManageSubcategoriesEnabled));
        OnPropertyChanged(nameof(CanAddItem));
        RaiseCommand(AddItemCommand);
        RaiseCommand(ManageSubcategoriesCommand);
        RaiseCommand(ToggleSubcategoriesCommand);
        RaiseCommand(ToggleSelectModeCommand);
    }

    private static void RaiseCommand(ICommand command)
    {
        if (command is RelayCommand relay)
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
        RaiseToolbarState();
    }

    private void OnManagerClosed()
    {
        StatusMessage = "Add, edit, or delete items. Changes save automatically.";
        RaiseToolbarState();
    }

    private void GoBack()
    {
        if (!TryLeaveUnsaved(_goBack))
        {
            return;
        }

        _goBack();
    }

    internal bool HasUnsavedChanges
        => Editor.IsDirty || Manager.IsAddFormDirty;

    internal string UnsavedChangesLabel
        => Editor.IsDirty
            ? Editor.UnsavedChangesLabel
            : Manager.UnsavedChangesLabel;

    internal void DiscardUnsavedChanges()
    {
        if (Editor.IsOpen)
        {
            Editor.Close();
            StatusMessage = "Add, edit, or delete items. Changes save automatically.";
            RaiseAddItemState();
            RaiseToolbarState();
        }

        if (Manager.IsOpen)
        {
            Manager.Close();
        }
    }

    private bool TryLeaveUnsaved(Action continueAction)
    {
        if (_tryLeaveUnsaved is null)
        {
            return true;
        }

        return _tryLeaveUnsaved(continueAction);
    }

    private void ToggleSubcategories(object? parameter)
    {
        if (!CanToggleSubcategories)
        {
            return;
        }

        SetSubcategoriesEnabled(!_category.SubcategoriesEnabled);
    }

    private void ApplySubcategoryMode()
    {
        SubcategoriesEnabled = _category.SubcategoriesEnabled;
        HasSubcategories = _category.SubcategoriesEnabled;
        IsFlatList = !_category.SubcategoriesEnabled;
        CanManageSubcategories = _category.SubcategoriesEnabled;
        RaiseToolbarState();
        if (!_category.SubcategoriesEnabled && _isSelectMode)
        {
            ExitSelectMode();
        }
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
            ApplySelectionToVisibleRows();
            RefreshSelectionState();
            RaiseEditNavigation();
            return;
        }

        var flatItems = _category.CollectItems();
        var flat = FilterItems(flatItems, fillHex: null, query, categoryName: null, subcategoryId: null);
        for (var i = 0; i < flat.Count; i++)
        {
            VisibleLines.Add(flat[i]);
        }

        ApplyPendingDeleteHighlight();
        ApplySelectionToVisibleRows();
        RefreshSelectionState();
        RaiseEditNavigation();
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

    private void ToggleSelectMode(object? parameter)
    {
        if (_isSelectMode)
        {
            ExitSelectMode();
            return;
        }

        EnterSelectMode();
    }

    private void ToggleItemSelect(object? parameter)
    {
        if (!_isSelectMode || parameter is not string itemId)
        {
            return;
        }

        if (_selectedItemIds.Contains(itemId))
        {
            _selectedItemIds.Remove(itemId);
        }
        else
        {
            _selectedItemIds.Add(itemId);
        }

        IsAssignMenuOpen = false;
        ApplySelectionToVisibleRows();
        RefreshSelectionState();
    }

    private void ToggleSectionSelect(object? parameter)
    {
        if (!_isSelectMode || parameter is not string subcategoryId)
        {
            return;
        }

        var section = FindVisibleSection(subcategoryId);
        if (section is null)
        {
            return;
        }

        var selectAll = !section.AreAllSelected;
        for (var i = 0; i < section.Lines.Count; i++)
        {
            if (selectAll)
            {
                _selectedItemIds.Add(section.Lines[i].Id);
            }
            else
            {
                _selectedItemIds.Remove(section.Lines[i].Id);
            }
        }

        IsAssignMenuOpen = false;
        ApplySelectionToVisibleRows();
        RefreshSelectionState();
    }

    private void ToggleAssignMenu(object? parameter)
    {
        if (!_isSelectMode || SelectedCount == 0)
        {
            return;
        }

        if (_isAssignMenuOpen)
        {
            IsAssignMenuOpen = false;
            return;
        }

        OpenAssignMenu();
    }

    private void AssignSelected(object? parameter)
    {
        if (!_isSelectMode || parameter is not string subcategoryId || _selectedItemIds.Count == 0)
        {
            return;
        }

        var assigned = 0;
        var ids = new string[_selectedItemIds.Count];
        _selectedItemIds.CopyTo(ids);
        for (var i = 0; i < ids.Length; i++)
        {
            var item = _category.FindItem(ids[i], out _);
            if (item is null)
            {
                continue;
            }

            if (_category.UpdateItem(item.Id, item.Name, item.InputAmount, item.InputPeriod, subcategoryId))
            {
                assigned++;
            }
        }

        var targetName = BudgetCategory.IsUncategorizedId(subcategoryId)
            ? "Uncategorised"
            : _category.FindSubcategory(subcategoryId)?.Name ?? "subcategory";
        ExitSelectMode();
        _onBudgetChanged();
        Refresh();
        StatusMessage = assigned == 1
            ? "Assigned 1 item to " + targetName + "."
            : "Assigned " + assigned + " items to " + targetName + ".";
    }

    private void RebuildAssignOptions()
    {
        AssignOptions.Clear();
        AssignOptions.Add(new BulkAssignOptionViewModel(
            BudgetCategory.UncategorizedId,
            "Uncategorised",
            BudgetCategory.UncategorizedFillHex,
            AssignSelectedCommand));
        for (var i = 0; i < _category.Subcategories.Count; i++)
        {
            var subcategory = _category.Subcategories[i];
            AssignOptions.Add(new BulkAssignOptionViewModel(
                subcategory.Id,
                subcategory.Name,
                subcategory.FillHex,
                AssignSelectedCommand));
        }
    }

    private void ApplySelectionToVisibleRows()
    {
        for (var s = 0; s < VisibleSections.Count; s++)
        {
            var section = VisibleSections[s];
            section.ConfigureSelect(_isSelectMode, ToggleSectionSelectCommand);
            for (var i = 0; i < section.Lines.Count; i++)
            {
                var line = section.Lines[i];
                line.ConfigureSelect(
                    _isSelectMode,
                    _selectedItemIds.Contains(line.Id),
                    ToggleItemSelectCommand);
            }

            section.RefreshSelectionState();
        }
    }

    private void RefreshSelectionState()
    {
        PruneMissingSelections();
        SelectedCount = _selectedItemIds.Count;
        if (SelectedCount == 0)
        {
            IsAssignMenuOpen = false;
        }
    }

    private void PruneMissingSelections()
    {
        if (_selectedItemIds.Count == 0)
        {
            return;
        }

        var stale = new List<string>();
        foreach (var itemId in _selectedItemIds)
        {
            if (_category.FindItem(itemId, out _) is null)
            {
                stale.Add(itemId);
            }
        }

        for (var i = 0; i < stale.Count; i++)
        {
            _selectedItemIds.Remove(stale[i]);
        }
    }
}
