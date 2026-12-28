using System.Windows.Input;
using Avalonia.Media;

namespace SLHomeBudgetManager.ViewModels;

public sealed class HistoryScopeOptionViewModel : ViewModelBase
{
    private bool _isSelected;

    public HistoryScopeOptionViewModel(string id, string label, ICommand selectCommand)
    {
        Id = id;
        Label = label;
        SelectCommand = selectCommand;
    }

    public string Id { get; }

    public string Label { get; }

    public ICommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class HistoryChoiceViewModel : ViewModelBase
{
    private bool _isSelected;

    public HistoryChoiceViewModel(string id, string label, ICommand selectCommand)
    {
        Id = id;
        Label = label;
        SelectCommand = selectCommand;
    }

    public string Id { get; }

    public string Label { get; }

    public ICommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class HistorySeriesToggleViewModel : ViewModelBase
{
    private bool _isVisible = true;

    public HistorySeriesToggleViewModel(string id, string name, string colorHex, ICommand toggleCommand)
    {
        Id = id;
        Name = name;
        AccentBrush = Brush.Parse(colorHex);
        ToggleCommand = toggleCommand;
    }

    public string Id { get; }

    public string Name { get; }

    public IBrush AccentBrush { get; }

    public ICommand ToggleCommand { get; }

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (SetProperty(ref _isVisible, value))
            {
                OnPropertyChanged(nameof(IsOff));
            }
        }
    }

    public bool IsOff => !_isVisible;
}

public sealed class HistoryYearAmountViewModel
{
    public HistoryYearAmountViewModel(int year, string amountText)
    {
        Year = year;
        YearText = year.ToString();
        AmountText = amountText;
    }

    public int Year { get; }

    public string YearText { get; }

    public string AmountText { get; }
}

public sealed class HistoryChangeViewModel
{
    public HistoryChangeViewModel(string label, string dollarText, string percentText)
    {
        Label = label;
        DollarText = dollarText;
        PercentText = percentText;
    }

    public string Label { get; }

    public string DollarText { get; }

    public string PercentText { get; }
}

public sealed class HistoryTableRowViewModel
{
    public HistoryTableRowViewModel(
        string name,
        string colorHex,
        IReadOnlyList<HistoryYearAmountViewModel> yearAmounts,
        IReadOnlyList<HistoryChangeViewModel> yearOverYear,
        string spanDollarText,
        string spanPercentText)
    {
        Name = name;
        AccentBrush = Brush.Parse(colorHex);
        YearAmounts = yearAmounts;
        YearOverYear = yearOverYear;
        SpanDollarText = spanDollarText;
        SpanPercentText = spanPercentText;
    }

    public string Name { get; }

    public IBrush AccentBrush { get; }

    public IReadOnlyList<HistoryYearAmountViewModel> YearAmounts { get; }

    public IReadOnlyList<HistoryChangeViewModel> YearOverYear { get; }

    public string SpanDollarText { get; }

    public string SpanPercentText { get; }
}
