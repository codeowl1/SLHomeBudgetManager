using System.Collections.ObjectModel;
using System.Windows.Input;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class SubcategoryManagerViewModel : ViewModelBase
{
    private readonly BudgetCategory _category;
    private readonly Action _onChanged;
    private readonly Action _onClosed;
    private readonly Func<Action, bool>? _tryLeaveUnsaved;
    private bool _isOpen;
    private bool _isAddFormOpen;
    private string _newName = string.Empty;
    private string _newFillHex = SubcategoryPalette.Default.FillHex;
    private string _openedNewFillHex = SubcategoryPalette.Default.FillHex;
    private string _validationMessage = string.Empty;
    private ColourSwatchViewModel? _selectedNewSwatch;
    private string? _pendingDeleteId;
    private string _pendingDeleteName = string.Empty;
    private int _addFormGeneration;

    public SubcategoryManagerViewModel(
        BudgetCategory category,
        Action onChanged,
        Action onClosed,
        Func<Action, bool>? tryLeaveUnsaved = null)
    {
        _category = category;
        _onChanged = onChanged;
        _onClosed = onClosed;
        _tryLeaveUnsaved = tryLeaveUnsaved;
        CloseCommand = new RelayCommand(RequestClose);
        ShowAddFormCommand = new RelayCommand(_ => ShowAddForm(), _ => CanShowAddForm);
        CancelAddCommand = new RelayCommand(CancelAdd);
        AddCommand = new RelayCommand(Add);
        DeleteCommand = new RelayCommand(Delete);
        ConfirmDeleteCommand = new RelayCommand(ConfirmDelete);
        CancelDeleteCommand = new RelayCommand(CancelDelete);
        SelectNewColourCommand = new RelayCommand(SelectNewColour);
        Rows = [];
        NewSwatches = [];
        RebuildNewSwatches();
    }

    public ObservableCollection<ManagedSubcategoryViewModel> Rows { get; }

    public ObservableCollection<ColourSwatchViewModel> NewSwatches { get; }

    public ICommand CloseCommand { get; }

    public ICommand ShowAddFormCommand { get; }

    public ICommand CancelAddCommand { get; }

    public ICommand AddCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand ConfirmDeleteCommand { get; }

    public ICommand CancelDeleteCommand { get; }

    public ICommand SelectNewColourCommand { get; }

    public bool IsOpen
    {
        get => _isOpen;
        private set => SetProperty(ref _isOpen, value);
    }

    public bool IsAddFormOpen
    {
        get => _isAddFormOpen;
        private set
        {
            if (SetProperty(ref _isAddFormOpen, value))
            {
                OnPropertyChanged(nameof(CanShowAddForm));
                RaiseShowAddFormCommand();
            }
        }
    }

    public bool CanShowAddForm => !IsAddFormOpen;

    public int AddFormGeneration => _addFormGeneration;

    public bool IsAddFormDirty
        => IsAddFormOpen
            && (!string.IsNullOrEmpty(NewName)
                || !string.Equals(_newFillHex, _openedNewFillHex, StringComparison.OrdinalIgnoreCase));

    public string UnsavedChangesLabel
    {
        get
        {
            var name = NewName.Trim();
            return string.IsNullOrWhiteSpace(name) ? "New subcategory" : name;
        }
    }

    public bool IsDeleteConfirmVisible => !string.IsNullOrWhiteSpace(_pendingDeleteId);

    public string DeleteConfirmText
        => string.IsNullOrWhiteSpace(_pendingDeleteName)
            ? "Delete this subcategory?"
            : "Delete \"" + _pendingDeleteName + "\"?";

    public string NewName
    {
        get => _newName;
        set
        {
            if (SetProperty(ref _newName, value))
            {
                ValidationMessage = string.Empty;
            }
        }
    }

    public string ValidationMessage
    {
        get => _validationMessage;
        private set
        {
            if (SetProperty(ref _validationMessage, value))
            {
                OnPropertyChanged(nameof(HasValidationMessage));
            }
        }
    }

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(_validationMessage);

    public void Open()
    {
        RefreshRows();
        ResetAddForm();
        ValidationMessage = string.Empty;
        IsOpen = true;
    }

    public void ShowAddForm()
    {
        if (!IsOpen)
        {
            Open();
        }

        ResetAddForm();
        IsAddFormOpen = true;
        _openedNewFillHex = _newFillHex;
        _addFormGeneration++;
        OnPropertyChanged(nameof(AddFormGeneration));
    }

    public void RequestClose()
    {
        if (!IsOpen)
        {
            return;
        }

        if (_tryLeaveUnsaved is not null && !_tryLeaveUnsaved(Close))
        {
            return;
        }

        Close();
    }

    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        ResetAddForm();
        CancelDelete();
        ValidationMessage = string.Empty;
        _onClosed();
    }

    public void RefreshRows()
    {
        Rows.Clear();
        for (var i = 0; i < _category.Subcategories.Count; i++)
        {
            Rows.Add(new ManagedSubcategoryViewModel(
                _category.Subcategories[i],
                Rename,
                Recolour,
                DeleteCommand));
        }
    }

    private void Add()
    {
        var name = NewName.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ValidationMessage = "Enter a subcategory name.";
            return;
        }

        if (_category.HasSubcategoryName(name))
        {
            ValidationMessage = "That subcategory name is already used.";
            return;
        }

        var fillHex = _selectedNewSwatch?.FillHex ?? SubcategoryPalette.Default.FillHex;
        var accentHex = _selectedNewSwatch?.AccentHex ?? SubcategoryPalette.AccentForFill(fillHex);
        _category.AddSubcategory(name, fillHex, accentHex);
        ResetAddForm();
        ValidationMessage = string.Empty;
        RefreshRows();
        _onChanged();
    }

    private void CancelAdd()
    {
        ResetAddForm();
        ValidationMessage = string.Empty;
    }

    private void ResetAddForm()
    {
        NewName = string.Empty;
        SelectNewFill(SubcategoryPalette.Default.FillHex);
        _openedNewFillHex = _newFillHex;
        IsAddFormOpen = false;
    }

    private void Rename(ManagedSubcategoryViewModel row, string name)
    {
        var trimmed = name.Trim();
        var current = _category.FindSubcategory(row.Id);
        if (current is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(trimmed))
        {
            ValidationMessage = "Enter a subcategory name.";
            return;
        }

        if (_category.HasSubcategoryName(trimmed, row.Id))
        {
            ValidationMessage = "That subcategory name is already used.";
            return;
        }

        if (string.Equals(current.Name, trimmed, StringComparison.Ordinal))
        {
            ValidationMessage = string.Empty;
            return;
        }

        _category.UpdateSubcategory(row.Id, trimmed, current.FillHex, current.AccentHex);
        ValidationMessage = string.Empty;
        _onChanged();
    }

    private void Recolour(ManagedSubcategoryViewModel row, ColourSwatchViewModel swatch)
    {
        var current = _category.FindSubcategory(row.Id);
        if (current is null)
        {
            return;
        }

        if (string.Equals(current.FillHex, swatch.FillHex, StringComparison.OrdinalIgnoreCase))
        {
            row.ApplyFill(swatch.FillHex);
            return;
        }

        _category.UpdateSubcategory(row.Id, current.Name, swatch.FillHex, swatch.AccentHex);
        row.ApplyFill(swatch.FillHex);
        ValidationMessage = string.Empty;
        _onChanged();
    }

    private void Delete(object? parameter)
    {
        var id = parameter as string ?? (parameter as ManagedSubcategoryViewModel)?.Id;
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        var subcategory = _category.FindSubcategory(id);
        if (subcategory is null)
        {
            return;
        }

        if (subcategory.ItemCount > 0)
        {
            ValidationMessage = "Move or delete the items in \"" + subcategory.Name + "\" before removing it.";
            return;
        }

        _pendingDeleteId = subcategory.Id;
        _pendingDeleteName = subcategory.Name;
        OnPropertyChanged(nameof(IsDeleteConfirmVisible));
        OnPropertyChanged(nameof(DeleteConfirmText));
        ValidationMessage = string.Empty;
    }

    private void ConfirmDelete()
    {
        if (string.IsNullOrWhiteSpace(_pendingDeleteId))
        {
            return;
        }

        var id = _pendingDeleteId;
        if (_category.RemoveSubcategory(id))
        {
            CancelDelete();
            ValidationMessage = string.Empty;
            RefreshRows();
            _onChanged();
            return;
        }

        CancelDelete();
        ValidationMessage = "Could not delete that subcategory.";
    }

    private void CancelDelete()
    {
        if (_pendingDeleteId is null && string.IsNullOrEmpty(_pendingDeleteName))
        {
            return;
        }

        _pendingDeleteId = null;
        _pendingDeleteName = string.Empty;
        OnPropertyChanged(nameof(IsDeleteConfirmVisible));
        OnPropertyChanged(nameof(DeleteConfirmText));
    }

    private void RaiseShowAddFormCommand()
    {
        if (ShowAddFormCommand is RelayCommand relay)
        {
            relay.RaiseCanExecuteChanged();
        }
    }

    private void SelectNewColour(object? parameter)
    {
        if (parameter is ColourSwatchViewModel swatch)
        {
            SelectNewFill(swatch.FillHex);
        }
    }

    private void SelectNewFill(string fillHex)
    {
        _newFillHex = fillHex;
        for (var i = 0; i < NewSwatches.Count; i++)
        {
            var selected = string.Equals(NewSwatches[i].FillHex, fillHex, StringComparison.OrdinalIgnoreCase);
            NewSwatches[i].IsSelected = selected;
            if (selected)
            {
                _selectedNewSwatch = NewSwatches[i];
            }
        }
    }

    private void RebuildNewSwatches()
    {
        NewSwatches.Clear();
        for (var i = 0; i < SubcategoryPalette.Swatches.Count; i++)
        {
            NewSwatches.Add(new ColourSwatchViewModel(SubcategoryPalette.Swatches[i], SelectNewColourCommand));
        }

        SelectNewFill(_newFillHex);
    }
}
