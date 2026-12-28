using System.Collections.ObjectModel;
using System.Windows.Input;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class DashboardViewModel : ViewModelBase
{
    private string _heroPeriodLabel = "Weekly";
    private string _incomeHero = string.Empty;
    private string _outgoingHero = string.Empty;
    private string _remainingHero = string.Empty;

    public DashboardViewModel(BudgetSnapshot snapshot, ICommand openCategoryCommand, ICommand openSubcategoryCommand)
    {
        Title = snapshot.Title;
        Income = new SummaryMetricViewModel(
            "Total Income",
            "After-tax household income",
            snapshot.IncomeYearly,
            "#1F8A4C",
            "#E5F6EB");
        Outgoing = new SummaryMetricViewModel(
            "Total Outgoing",
            "Living, debt, savings, giving, spending",
            snapshot.OutgoingYearly,
            "#C23B3B",
            "#FDECEC");
        Remaining = new SummaryMetricViewModel(
            "Total Remaining",
            "Income minus outgoing",
            snapshot.RemainingYearly,
            "#D97706",
            "#FFF4E5");

        IncomeRow = new PeriodTotalsRowViewModel("Total Income", snapshot.IncomeYearly, "#1F8A4C", "#FFFFFF", "#E8F8EE");
        OutgoingRow = new PeriodTotalsRowViewModel("Total Outgoing", snapshot.OutgoingYearly, "#C23B3B", "#FFFFFF", "#FDECEC");
        RemainingRow = new PeriodTotalsRowViewModel("Total Remaining", snapshot.RemainingYearly, "#D97706", "#FFFFFF", "#FFF4E5");

        var outgoingRows = new List<OutgoingCategoryRowViewModel>(snapshot.OutgoingCategories.Count);
        for (var i = 0; i < snapshot.OutgoingCategories.Count; i++)
        {
            outgoingRows.Add(new OutgoingCategoryRowViewModel(
                snapshot.OutgoingCategories[i],
                snapshot.OutgoingYearly,
                openCategoryCommand));
        }

        OutgoingCategories = new ObservableCollection<OutgoingCategoryRowViewModel>(outgoingRows);

        var living = snapshot.FindCategory("living-expenses")
            ?? throw new InvalidOperationException("Living Expenses category is missing from the sample budget.");

        var cards = new List<SubcategoryCardViewModel>(living.Subcategories.Count);
        for (var i = 0; i < living.Subcategories.Count; i++)
        {
            cards.Add(new SubcategoryCardViewModel(living.Subcategories[i], living.YearlyAmount, openSubcategoryCommand));
        }

        LivingSubcategories = new ObservableCollection<SubcategoryCardViewModel>(cards);
        LivingWeeklyText = MoneyMath.Format(living.WeeklyAmount);
        LivingMonthlyText = MoneyMath.Format(living.MonthlyAmount);
        LivingYearlyText = MoneyMath.Format(living.YearlyAmount);
        SurplusNote = "Weekly surplus " + Remaining.WeeklyText + " · yearly surplus " + Remaining.YearlyText + ". Income covers outgoing with a small buffer.";
        OpenIncomeCommand = openCategoryCommand;
        OpenLivingCommand = openCategoryCommand;
        ApplyPeriod(BudgetPeriod.Weekly);
    }

    public void ApplyPeriod(BudgetPeriod period)
    {
        HeroPeriodLabel = MoneyMath.FormatPeriod(period);
        IncomeHero = Income.AmountFor(period);
        OutgoingHero = Outgoing.AmountFor(period);
        RemainingHero = Remaining.AmountFor(period);
    }

    public string Title { get; }

    public SummaryMetricViewModel Income { get; }

    public SummaryMetricViewModel Outgoing { get; }

    public SummaryMetricViewModel Remaining { get; }

    public PeriodTotalsRowViewModel IncomeRow { get; }

    public PeriodTotalsRowViewModel OutgoingRow { get; }

    public PeriodTotalsRowViewModel RemainingRow { get; }

    public ObservableCollection<OutgoingCategoryRowViewModel> OutgoingCategories { get; }

    public ObservableCollection<SubcategoryCardViewModel> LivingSubcategories { get; }

    public string LivingWeeklyText { get; }

    public string LivingMonthlyText { get; }

    public string LivingYearlyText { get; }

    public string SurplusNote { get; }

    public ICommand OpenIncomeCommand { get; }

    public ICommand OpenLivingCommand { get; }

    public string HeroPeriodLabel
    {
        get => _heroPeriodLabel;
        private set => SetProperty(ref _heroPeriodLabel, value);
    }

    public string IncomeHero
    {
        get => _incomeHero;
        private set => SetProperty(ref _incomeHero, value);
    }

    public string OutgoingHero
    {
        get => _outgoingHero;
        private set => SetProperty(ref _outgoingHero, value);
    }

    public string RemainingHero
    {
        get => _remainingHero;
        private set => SetProperty(ref _remainingHero, value);
    }
}
