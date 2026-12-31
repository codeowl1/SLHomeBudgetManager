using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.ViewModels;

public sealed class DashboardViewModel : ViewModelBase
{
    private readonly BudgetSnapshot _snapshot;
    private readonly ICommand _openSubcategoryCommand;
    private string _heroPeriodLabel = "Weekly";
    private string _incomeHero = string.Empty;
    private string _outgoingHero = string.Empty;
    private string _remainingHero = string.Empty;
    private IBrush _remainingHeroBrush = RemainingColour.ZeroBrush;
    private string _livingWeeklyText = string.Empty;
    private string _livingMonthlyText = string.Empty;
    private string _livingYearlyText = string.Empty;
    private string _surplusNote = string.Empty;
    private string _livingSubcategoriesNote = string.Empty;
    private bool _showLivingSubcategoryCards;
    private bool _showLivingSubcategoriesNote;
    private BudgetPeriod _period = BudgetPeriod.Weekly;

    public DashboardViewModel(
        BudgetSnapshot snapshot,
        ICommand openCategoryCommand,
        ICommand openSubcategoryCommand,
        ObservableCollection<PeriodOptionViewModel> periodOptions)
    {
        _snapshot = snapshot;
        _openSubcategoryCommand = openSubcategoryCommand;
        PeriodOptions = periodOptions;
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

        IncomeRow = new PeriodTotalsRowViewModel("Total Income", snapshot.IncomeYearly, "#1F8A4C", "#1F8A4C", "#E5F6EB");
        OutgoingRow = new PeriodTotalsRowViewModel("Total Outgoing", snapshot.OutgoingYearly, "#C23B3B", "#C23B3B", "#FDECEC");
        RemainingRow = new PeriodTotalsRowViewModel("Total Remaining", snapshot.RemainingYearly, "#D97706", "#D97706", "#FFF4E5");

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
        IncomeSecondaryFigures = [];
        OutgoingSecondaryFigures = [];
        RemainingSecondaryFigures = [];
        OpenIncomeCommand = openCategoryCommand;
        OpenLivingCommand = openCategoryCommand;
        Refresh();
        ApplyPeriod(BudgetPeriod.Weekly);
    }

    public void ApplyPeriod(BudgetPeriod period)
    {
        _period = period;
        HeroPeriodLabel = MoneyMath.FormatPeriod(period);
        IncomeHero = Income.AmountFor(period);
        OutgoingHero = Outgoing.AmountFor(period);
        RemainingHero = Remaining.AmountFor(period);
        RemainingHeroBrush = Remaining.AmountBrushFor(period);
        ReplaceSecondaryFigures(IncomeSecondaryFigures, Income, colourRemaining: false);
        ReplaceSecondaryFigures(OutgoingSecondaryFigures, Outgoing, colourRemaining: false);
        ReplaceSecondaryFigures(RemainingSecondaryFigures, Remaining, colourRemaining: true);
    }

    public static BudgetPeriod[] OtherPeriods(BudgetPeriod selected)
    {
        var others = new BudgetPeriod[3];
        var next = 0;
        ReadOnlySpan<BudgetPeriod> order =
        [
            BudgetPeriod.Weekly,
            BudgetPeriod.Fortnightly,
            BudgetPeriod.Monthly,
            BudgetPeriod.Yearly
        ];
        for (var i = 0; i < order.Length; i++)
        {
            if (order[i] == selected)
            {
                continue;
            }

            others[next++] = order[i];
        }

        return others;
    }

    public void Refresh()
    {
        Income.Update(_snapshot.IncomeYearly);
        Outgoing.Update(_snapshot.OutgoingYearly);
        Remaining.Update(_snapshot.RemainingYearly);
        IncomeRow.Update(_snapshot.IncomeYearly);
        OutgoingRow.Update(_snapshot.OutgoingYearly);
        RemainingRow.Update(_snapshot.RemainingYearly);

        for (var i = 0; i < OutgoingCategories.Count; i++)
        {
            var category = _snapshot.FindCategory(OutgoingCategories[i].Id);
            if (category is not null)
            {
                OutgoingCategories[i].Update(category, _snapshot.OutgoingYearly);
            }
        }

        var living = _snapshot.FindCategory("living-expenses")
            ?? throw new InvalidOperationException("Living Expenses category is missing from the sample budget.");

        LivingWeeklyText = MoneyMath.Format(living.WeeklyAmount);
        LivingMonthlyText = MoneyMath.Format(living.MonthlyAmount);
        LivingYearlyText = MoneyMath.Format(living.YearlyAmount);
        SurplusNote = RemainingColour.FormatSummaryNote(Remaining.WeeklyAmount, Remaining.YearlyAmount);

        LivingSubcategories.Clear();
        if (living.SubcategoriesEnabled)
        {
            for (var i = 0; i < living.Subcategories.Count; i++)
            {
                LivingSubcategories.Add(new SubcategoryCardViewModel(
                    living.Subcategories[i],
                    living.YearlyAmount,
                    _openSubcategoryCommand));
            }
        }

        ShowLivingSubcategoryCards = living.SubcategoriesEnabled && LivingSubcategories.Count > 0;
        ShowLivingSubcategoriesNote = !ShowLivingSubcategoryCards;
        LivingSubcategoriesNote = living.SubcategoriesEnabled
            ? "No Living Expenses subcategories yet. Add groups from the Living Expenses tab."
            : "Subcategories are turned off for Living Expenses. Turn them on from that tab to see colour groups here.";

        ApplyPeriod(_period);
    }

    public string Title { get; }

    public SummaryMetricViewModel Income { get; }

    public SummaryMetricViewModel Outgoing { get; }

    public SummaryMetricViewModel Remaining { get; }

    public ObservableCollection<HeroSecondaryFigureViewModel> IncomeSecondaryFigures { get; }

    public ObservableCollection<HeroSecondaryFigureViewModel> OutgoingSecondaryFigures { get; }

    public ObservableCollection<HeroSecondaryFigureViewModel> RemainingSecondaryFigures { get; }

    public PeriodTotalsRowViewModel IncomeRow { get; }

    public PeriodTotalsRowViewModel OutgoingRow { get; }

    public PeriodTotalsRowViewModel RemainingRow { get; }

    public ObservableCollection<PeriodOptionViewModel> PeriodOptions { get; }

    public ObservableCollection<OutgoingCategoryRowViewModel> OutgoingCategories { get; }

    public ObservableCollection<SubcategoryCardViewModel> LivingSubcategories { get; }

    public string LivingWeeklyText
    {
        get => _livingWeeklyText;
        private set => SetProperty(ref _livingWeeklyText, value);
    }

    public string LivingMonthlyText
    {
        get => _livingMonthlyText;
        private set => SetProperty(ref _livingMonthlyText, value);
    }

    public string LivingYearlyText
    {
        get => _livingYearlyText;
        private set => SetProperty(ref _livingYearlyText, value);
    }

    public string SurplusNote
    {
        get => _surplusNote;
        private set => SetProperty(ref _surplusNote, value);
    }

    public string LivingSubcategoriesNote
    {
        get => _livingSubcategoriesNote;
        private set => SetProperty(ref _livingSubcategoriesNote, value);
    }

    public bool ShowLivingSubcategoryCards
    {
        get => _showLivingSubcategoryCards;
        private set => SetProperty(ref _showLivingSubcategoryCards, value);
    }

    public bool ShowLivingSubcategoriesNote
    {
        get => _showLivingSubcategoriesNote;
        private set => SetProperty(ref _showLivingSubcategoriesNote, value);
    }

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

    public IBrush RemainingHeroBrush
    {
        get => _remainingHeroBrush;
        private set => SetProperty(ref _remainingHeroBrush, value);
    }

    private void ReplaceSecondaryFigures(
        ObservableCollection<HeroSecondaryFigureViewModel> figures,
        SummaryMetricViewModel metric,
        bool colourRemaining)
    {
        figures.Clear();
        var others = OtherPeriods(_period);
        for (var i = 0; i < others.Length; i++)
        {
            var period = others[i];
            var amount = metric.AmountValueFor(period);
            figures.Add(new HeroSecondaryFigureViewModel(
                MoneyMath.FormatPeriod(period),
                metric.AmountFor(period),
                colourRemaining ? RemainingColour.BrushFor(amount) : RemainingColour.ZeroBrush));
        }
    }
}
