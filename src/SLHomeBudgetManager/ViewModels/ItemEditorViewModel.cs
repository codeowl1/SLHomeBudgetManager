using System.Collections.ObjectModel;
using System.Windows.Input;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class ItemEditorViewModel : ViewModelBase
{
    private readonly Action _save;
    private readonly Action _cancel;
    private bool _isOpen;
    private bool _isEditing;
    private string? _itemId;
    private string _title = "Add item";
    private string _name = string.Empty;
    private string _amountText = string.Empty;
    private BudgetPeriod _period = BudgetPeriod.Yearly;
    private bool _showSubcategoryPicker;
    private SubcategoryOptionViewModel? _selectedSubcategory;
    private string _previewWeekly = MoneyMath.Format(0m);
    private string _previewFortnightly = MoneyMath.Format(0m);
    private string _previewMonthly = MoneyMath.Format(0m);
    private string _previewYearly = MoneyMath.Format(0m);
    private string _validationMessage = string.Empty;
    private bool _highlightWeekly;
    private bool _highlightFortnightly;
    private bool _highlightMonthly;
    private bool _highlightYearly = true;
    private bool _showValidation;
    private string _openedName = string.Empty;
    private string _openedAmountText = string.Empty;
    private BudgetPeriod _openedPeriod = BudgetPeriod.Yearly;
    private string? _openedSubcategoryId;
    private int _openGeneration;

    public ItemEditorViewModel(Action save, Action cancel)
    {
        _save = save;
        _cancel = cancel;
        SaveCommand = new RelayCommand(_ => Save(), _ => CanSave);
        CancelCommand = new RelayCommand(Cancel);
        SelectPeriodCommand = new RelayCommand(SelectPeriod);
        Subcategories = [];
    }

    public ICommand SaveCommand { get; }

    public ICommand CancelCommand { get; }

    public ICommand SelectPeriodCommand { get; }

    public ObservableCollection<SubcategoryOptionViewModel> Subcategories { get; }

    public bool IsOpen
    {
        get => _isOpen;
        private set => SetProperty(ref _isOpen, value);
    }

    public bool IsEditing
    {
        get => _isEditing;
        private set => SetProperty(ref _isEditing, value);
    }

    public string? ItemId => _itemId;

    public int OpenGeneration => _openGeneration;

    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                RefreshPreview();
            }
        }
    }

    public string AmountText
    {
        get => _amountText;
        set
        {
            if (SetProperty(ref _amountText, value))
            {
                RefreshPreview();
            }
        }
    }

    public BudgetPeriod Period
    {
        get => _period;
        private set => SetProperty(ref _period, value);
    }

    public bool ShowSubcategoryPicker
    {
        get => _showSubcategoryPicker;
        private set => SetProperty(ref _showSubcategoryPicker, value);
    }

    public SubcategoryOptionViewModel? SelectedSubcategory
    {
        get => _selectedSubcategory;
        set
        {
            if (SetProperty(ref _selectedSubcategory, value))
            {
                RefreshPreview();
            }
        }
    }

    public string PreviewWeekly
    {
        get => _previewWeekly;
        private set => SetProperty(ref _previewWeekly, value);
    }

    public string PreviewFortnightly
    {
        get => _previewFortnightly;
        private set => SetProperty(ref _previewFortnightly, value);
    }

    public string PreviewMonthly
    {
        get => _previewMonthly;
        private set => SetProperty(ref _previewMonthly, value);
    }

    public string PreviewYearly
    {
        get => _previewYearly;
        private set => SetProperty(ref _previewYearly, value);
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

    public bool CanSave { get; private set; }

    public bool IsDirty
        => IsOpen
            && (!string.Equals(Name, _openedName, StringComparison.Ordinal)
                || !string.Equals(AmountText, _openedAmountText, StringComparison.Ordinal)
                || Period != _openedPeriod
                || !string.Equals(SelectedSubcategory?.Id, _openedSubcategoryId, StringComparison.Ordinal));

    public string UnsavedChangesLabel
    {
        get
        {
            var current = Name.Trim();
            if (!string.IsNullOrWhiteSpace(current))
            {
                return current;
            }

            var opened = _openedName.Trim();
            if (!string.IsNullOrWhiteSpace(opened))
            {
                return opened;
            }

            return "New item";
        }
    }

    public bool HighlightWeekly
    {
        get => _highlightWeekly;
        private set => SetProperty(ref _highlightWeekly, value);
    }

    public bool HighlightFortnightly
    {
        get => _highlightFortnightly;
        private set => SetProperty(ref _highlightFortnightly, value);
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

    public void OpenAdd(BudgetCategory category)
    {
        IsEditing = false;
        _itemId = null;
        Title = "Add item";
        Name = string.Empty;
        AmountText = string.Empty;
        Period = category.DefaultInputPeriod;
        ConfigureSubcategories(
            category,
            selectedId: category.SubcategoriesEnabled && category.Subcategories.Count > 0
                ? category.Subcategories[0].Id
                : BudgetCategory.UncategorizedId);
        _showValidation = false;
        IsOpen = true;
        RefreshPreview();
        CaptureOpenedState();
        RaiseOpened();
    }

    public void OpenEdit(BudgetCategory category, BudgetItem item, string? subcategoryId)
    {
        IsEditing = true;
        _itemId = item.Id;
        Title = "Edit item";
        Name = item.Name;
        AmountText = item.InputAmount.ToString("0.##", MoneyMath.CurrencyCulture);
        Period = item.InputPeriod;
        ConfigureSubcategories(category, subcategoryId);
        _showValidation = false;
        IsOpen = true;
        RefreshPreview();
        CaptureOpenedState();
        RaiseOpened();
    }

    public void Close()
    {
        IsOpen = false;
        ValidationMessage = string.Empty;
    }

    private void RaiseOpened()
    {
        _openGeneration++;
        OnPropertyChanged(nameof(ItemId));
        OnPropertyChanged(nameof(OpenGeneration));
    }

    private void CaptureOpenedState()
    {
        _openedName = Name;
        _openedAmountText = AmountText;
        _openedPeriod = Period;
        _openedSubcategoryId = SelectedSubcategory?.Id;
    }

    public void RefreshSubcategories(BudgetCategory category)
    {
        ConfigureSubcategories(category, SelectedSubcategory?.Id);
    }

    public bool TryGetValues(out string name, out decimal amount, out BudgetPeriod period, out string? subcategoryId)
    {
        name = Name.Trim();
        amount = 0m;
        period = Period;
        subcategoryId = SelectedSubcategory?.Id;
        return CanSave && MoneyMath.TryParseAmount(AmountText, out amount);
    }

    public bool TryValidate()
    {
        _showValidation = true;
        RefreshPreview();
        return CanSave;
    }

    private void ConfigureSubcategories(BudgetCategory category, string? selectedId)
    {
        Subcategories.Clear();
        ShowSubcategoryPicker = category.SubcategoriesEnabled;
        if (!category.SubcategoriesEnabled)
        {
            SelectedSubcategory = null;
            return;
        }

        Subcategories.Add(new SubcategoryOptionViewModel(BudgetCategory.UncategorizedId, BudgetCategory.UncategorizedName));
        SubcategoryOptionViewModel? selected = null;
        for (var i = 0; i < category.Subcategories.Count; i++)
        {
            var option = new SubcategoryOptionViewModel(category.Subcategories[i].Id, category.Subcategories[i].Name);
            Subcategories.Add(option);
            if (selectedId is not null && string.Equals(option.Id, selectedId, StringComparison.Ordinal))
            {
                selected = option;
            }
        }

        if (selected is null && BudgetCategory.IsUncategorizedId(selectedId))
        {
            selected = Subcategories[0];
        }

        SelectedSubcategory = selected ?? (category.Subcategories.Count > 0 ? Subcategories[1] : Subcategories[0]);
    }

    private void SelectPeriod(object? parameter)
    {
        if (parameter is string periodName && MoneyMath.TryParsePeriod(periodName, out var period))
        {
            Period = period;
            RefreshPreview();
        }
    }

    private void RefreshPreview()
    {
        HighlightWeekly = Period == BudgetPeriod.Weekly;
        HighlightFortnightly = Period == BudgetPeriod.Fortnightly;
        HighlightMonthly = Period == BudgetPeriod.Monthly;
        HighlightYearly = Period == BudgetPeriod.Yearly;

        var nameOk = !string.IsNullOrWhiteSpace(Name);
        var amountOk = MoneyMath.TryParseAmount(AmountText, out var amount);
        var subcategoryOk = !ShowSubcategoryPicker || SelectedSubcategory is not null;

        if (!_showValidation)
        {
            ValidationMessage = string.Empty;
        }
        else if (!nameOk)
        {
            ValidationMessage = "Enter an item name.";
        }
        else if (string.IsNullOrWhiteSpace(AmountText))
        {
            ValidationMessage = "Enter an amount.";
        }
        else if (!amountOk)
        {
            ValidationMessage = "Enter a valid non-negative amount.";
        }
        else if (!subcategoryOk)
        {
            ValidationMessage = "Choose a subcategory.";
        }
        else
        {
            ValidationMessage = string.Empty;
        }

        CanSave = nameOk && amountOk && subcategoryOk;
        OnPropertyChanged(nameof(CanSave));
        if (SaveCommand is RelayCommand saveCommand)
        {
            saveCommand.RaiseCanExecuteChanged();
        }

        if (amountOk)
        {
            var yearly = MoneyMath.YearlyFromPeriod(amount, Period);
            PreviewWeekly = MoneyMath.Format(MoneyMath.WeeklyFromYearly(yearly));
            PreviewFortnightly = MoneyMath.Format(MoneyMath.FortnightlyFromYearly(yearly));
            PreviewMonthly = MoneyMath.Format(MoneyMath.MonthlyFromYearly(yearly));
            PreviewYearly = MoneyMath.Format(yearly);
        }
        else
        {
            PreviewWeekly = "—";
            PreviewFortnightly = "—";
            PreviewMonthly = "—";
            PreviewYearly = "—";
        }
    }

    private void Save()
    {
        _showValidation = true;
        RefreshPreview();
        if (CanSave)
        {
            _save();
        }
    }

    private void Cancel() => _cancel();
}
