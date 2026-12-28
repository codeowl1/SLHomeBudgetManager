using System.Windows.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class BudgetLineViewModel : ViewModelBase
{
    private bool _isPendingDelete;

    public BudgetLineViewModel(
        BudgetItem item,
        ICommand editCommand,
        ICommand requestDeleteCommand,
        string? fillHex = null,
        string? subcategoryId = null)
    {
        Id = item.Id;
        SubcategoryId = subcategoryId;
        Name = item.Name;
        WeeklyAmount = item.WeeklyAmount;
        FortnightlyAmount = item.FortnightlyAmount;
        MonthlyAmount = item.MonthlyAmount;
        YearlyAmount = item.YearlyAmount;
        WeeklyText = MoneyMath.Format(item.WeeklyAmount);
        FortnightlyText = MoneyMath.Format(item.FortnightlyAmount);
        MonthlyText = MoneyMath.Format(item.MonthlyAmount);
        YearlyText = MoneyMath.Format(item.YearlyAmount);
        NameFillBrush = fillHex is null ? Brushes.Transparent : Brush.Parse(fillHex);
        IsZero = item.YearlyAmount == 0m;
        EditCommand = editCommand;
        RequestDeleteCommand = requestDeleteCommand;
    }

    public string Id { get; }

    public string? SubcategoryId { get; }

    public string Name { get; }

    public decimal WeeklyAmount { get; }

    public decimal FortnightlyAmount { get; }

    public decimal MonthlyAmount { get; }

    public decimal YearlyAmount { get; }

    public string WeeklyText { get; }

    public string FortnightlyText { get; }

    public string MonthlyText { get; }

    public string YearlyText { get; }

    public IBrush NameFillBrush { get; }

    public bool IsZero { get; }

    public ICommand EditCommand { get; }

    public ICommand RequestDeleteCommand { get; }

    public bool IsPendingDelete
    {
        get => _isPendingDelete;
        set => SetProperty(ref _isPendingDelete, value);
    }
}
