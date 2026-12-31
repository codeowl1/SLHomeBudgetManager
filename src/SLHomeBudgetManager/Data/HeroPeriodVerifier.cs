using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Data;

internal static class HeroPeriodVerifier
{
    private static readonly BudgetPeriod[] Periods =
    [
        BudgetPeriod.Weekly,
        BudgetPeriod.Fortnightly,
        BudgetPeriod.Monthly,
        BudgetPeriod.Yearly
    ];

    public static int Run()
    {
        var failures = 0;

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();

        try
        {
            failures += VerifyOtherPeriodOrder();
            failures += VerifyDashboardPeriods();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL hero period verifier crashed: " + ex);
            failures++;
        }

        if (failures == 0)
        {
            Console.WriteLine("Hero period verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " hero period verification check(s) failed.");
        return 1;
    }

    private static int VerifyOtherPeriodOrder()
    {
        var failures = 0;
        failures += ExpectPeriods(DashboardViewModel.OtherPeriods(BudgetPeriod.Weekly), BudgetPeriod.Fortnightly, BudgetPeriod.Monthly, BudgetPeriod.Yearly, "weekly selection leaves fortnightly, monthly, yearly");
        failures += ExpectPeriods(DashboardViewModel.OtherPeriods(BudgetPeriod.Fortnightly), BudgetPeriod.Weekly, BudgetPeriod.Monthly, BudgetPeriod.Yearly, "fortnightly selection leaves weekly, monthly, yearly");
        failures += ExpectPeriods(DashboardViewModel.OtherPeriods(BudgetPeriod.Monthly), BudgetPeriod.Weekly, BudgetPeriod.Fortnightly, BudgetPeriod.Yearly, "monthly selection leaves weekly, fortnightly, yearly");
        failures += ExpectPeriods(DashboardViewModel.OtherPeriods(BudgetPeriod.Yearly), BudgetPeriod.Weekly, BudgetPeriod.Fortnightly, BudgetPeriod.Monthly, "yearly selection leaves weekly, fortnightly, monthly");
        return failures;
    }

    private static int VerifyDashboardPeriods()
    {
        var failures = 0;
        var window = App.CreateMainWindow("dashboard", checkForUpdatesOnStartup: false);
        window.Width = 1440;
        window.Height = 980;
        window.WindowState = WindowState.Normal;
        window.Show();
        PumpUntilSettled(window);

        try
        {
            var vm = window.DataContext as MainWindowViewModel
                ?? throw new InvalidOperationException("Main window view model missing.");

            failures += VerifyPeriodSet(window, vm, "sample remaining");

            var living = vm.Snapshot.FindCategory(SampleBudget.LivingExpensesId)
                ?? throw new InvalidOperationException("Living Expenses missing.");
            living.AddItem(BudgetItem.FromInput("Verifier Deficit", 10_000m, BudgetPeriod.Yearly), "house-utilities");
            vm.Snapshot.Recalculate();
            vm.Dashboard.Refresh();
            PumpUntilSettled(window);
            failures += Expect(vm.Snapshot.RemainingYearly < 0m, "added outgoing makes remaining negative");
            failures += VerifyPeriodSet(window, vm, "negative remaining");

            vm.Snapshot.ZeroAllAmounts();
            vm.Dashboard.Refresh();
            PumpUntilSettled(window);
            failures += Expect(vm.Snapshot.RemainingYearly == 0m, "zeroed budget remaining is zero");
            failures += VerifyPeriodSet(window, vm, "zero remaining");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static int VerifyPeriodSet(MainWindow window, MainWindowViewModel vm, string state)
    {
        var failures = 0;
        for (var i = 0; i < Periods.Length; i++)
        {
            var period = Periods[i];
            vm.SelectPeriodCommand.Execute(MoneyMath.FormatPeriod(period));
            PumpUntilSettled(window);
            failures += VerifySelectedPeriod(window, vm, period, state);
        }

        return failures;
    }

    private static int VerifySelectedPeriod(MainWindow window, MainWindowViewModel vm, BudgetPeriod period, string state)
    {
        var failures = 0;
        var prefix = state + " / " + MoneyMath.FormatPeriod(period);
        var dashboard = vm.Dashboard;
        var others = DashboardViewModel.OtherPeriods(period);

        failures += Expect(vm.SelectedPeriod == period, prefix + " selected period matches");
        failures += Expect(dashboard.HeroPeriodLabel == MoneyMath.FormatPeriod(period), prefix + " hero label matches the selection");
        failures += Expect(dashboard.IncomeHero == dashboard.Income.AmountFor(period), prefix + " income hero uses the selected period");
        failures += Expect(dashboard.OutgoingHero == dashboard.Outgoing.AmountFor(period), prefix + " outgoing hero uses the selected period");
        failures += Expect(dashboard.RemainingHero == dashboard.Remaining.AmountFor(period), prefix + " remaining hero uses the selected period");
        failures += ExpectBrush(dashboard.RemainingHeroBrush, RemainingColour.HexFor(dashboard.Remaining.AmountValueFor(period)), prefix + " remaining hero colour");

        failures += ExpectFigures(dashboard.IncomeSecondaryFigures, dashboard.Income, others, colourRemaining: false, prefix + " income");
        failures += ExpectFigures(dashboard.OutgoingSecondaryFigures, dashboard.Outgoing, others, colourRemaining: false, prefix + " outgoing");
        failures += ExpectFigures(dashboard.RemainingSecondaryFigures, dashboard.Remaining, others, colourRemaining: true, prefix + " remaining");

        var cards = FindHeroCards(window);
        failures += Expect(cards.Count == 3, prefix + " dashboard shows three hero cards");
        if (cards.Count == 3)
        {
            failures += ExpectCard(cards[0], "Total Income", dashboard.IncomeHero, dashboard.HeroPeriodLabel, dashboard.IncomeSecondaryFigures, colourRemaining: false, prefix + " income card");
            failures += ExpectCard(cards[1], "Total Outgoing", dashboard.OutgoingHero, dashboard.HeroPeriodLabel, dashboard.OutgoingSecondaryFigures, colourRemaining: false, prefix + " outgoing card");
            failures += ExpectCard(cards[2], "Total Remaining", dashboard.RemainingHero, dashboard.HeroPeriodLabel, dashboard.RemainingSecondaryFigures, colourRemaining: true, prefix + " remaining card");
        }

        return failures;
    }

    private static int ExpectFigures(
        IReadOnlyList<HeroSecondaryFigureViewModel> figures,
        SummaryMetricViewModel metric,
        BudgetPeriod[] others,
        bool colourRemaining,
        string prefix)
    {
        var failures = 0;
        failures += Expect(figures.Count == 3, prefix + " small row shows three periods");
        if (figures.Count != 3)
        {
            return failures;
        }

        for (var i = 0; i < 3; i++)
        {
            var period = others[i];
            var label = MoneyMath.FormatPeriod(period);
            failures += Expect(figures[i].Label == label, prefix + " small figure " + (i + 1) + " is " + label);
            failures += Expect(figures[i].AmountText == metric.AmountFor(period), prefix + " " + label + " amount matches");
            if (colourRemaining)
            {
                failures += ExpectBrush(figures[i].AmountBrush, RemainingColour.HexFor(metric.AmountValueFor(period)), prefix + " " + label + " remaining colour");
            }
        }

        return failures;
    }

    private static int ExpectCard(
        Border card,
        string title,
        string hero,
        string heroPeriod,
        IReadOnlyList<HeroSecondaryFigureViewModel> figures,
        bool colourRemaining,
        string prefix)
    {
        var failures = 0;
        var texts = VisibleTexts(card);
        failures += Expect(texts.Contains(title), prefix + " shows " + title);
        failures += Expect(texts.Contains(hero), prefix + " shows the hero amount");
        failures += Expect(CountText(card, heroPeriod) >= 1, prefix + " hero period label is " + heroPeriod);

        for (var i = 0; i < figures.Count; i++)
        {
            failures += Expect(texts.Contains(figures[i].Label), prefix + " small row shows " + figures[i].Label);
            failures += Expect(texts.Contains(figures[i].AmountText), prefix + " small row shows " + figures[i].Label + " amount");
            if (colourRemaining)
            {
                failures += Expect(
                    HasAmountBrush(card, figures[i].AmountText, figures[i].AmountBrush),
                    prefix + " " + figures[i].Label + " remaining amount keeps its colour");
            }
        }

        failures += Expect(CountText(card, heroPeriod) == 1, prefix + " selected period appears only as the hero label");
        return failures;
    }

    private static bool HasAmountBrush(Border card, string amountText, IBrush expected)
    {
        if (expected is not ISolidColorBrush expectedBrush)
        {
            return false;
        }

        foreach (var visual in card.GetVisualDescendants())
        {
            if (visual is TextBlock block
                && block.IsEffectivelyVisible
                && string.Equals(block.Text, amountText, StringComparison.Ordinal)
                && block.Foreground is ISolidColorBrush brush
                && brush.Color == expectedBrush.Color)
            {
                return true;
            }
        }

        return false;
    }

    private static int CountText(Border card, string text)
    {
        var count = 0;
        foreach (var visual in card.GetVisualDescendants())
        {
            if (visual is TextBlock block
                && block.IsEffectivelyVisible
                && string.Equals(block.Text, text, StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    private static HashSet<string> VisibleTexts(Border card)
    {
        var texts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var visual in card.GetVisualDescendants())
        {
            if (visual is TextBlock block && block.IsEffectivelyVisible && !string.IsNullOrEmpty(block.Text))
            {
                texts.Add(block.Text);
            }
        }

        return texts;
    }

    private static List<Border> FindHeroCards(MainWindow window)
    {
        var cards = new List<Border>();
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is not Border border || !border.Classes.Contains("card") || !border.IsEffectivelyVisible)
            {
                continue;
            }

            var texts = VisibleTexts(border);
            if (texts.Contains("After-tax household income")
                || texts.Contains("Living, debt, savings, giving, spending")
                || texts.Contains("Income minus outgoing"))
            {
                cards.Add(border);
            }
        }

        cards.Sort((left, right) =>
        {
            var leftPoint = left.TranslatePoint(new Point(0, 0), window) ?? default;
            var rightPoint = right.TranslatePoint(new Point(0, 0), window) ?? default;
            return leftPoint.X.CompareTo(rightPoint.X);
        });
        return cards;
    }

    private static void PumpUntilSettled(MainWindow window)
    {
        for (var i = 0; i < 12; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static int ExpectPeriods(BudgetPeriod[] actual, BudgetPeriod first, BudgetPeriod second, BudgetPeriod third, string name)
        => Expect(actual.Length == 3 && actual[0] == first && actual[1] == second && actual[2] == third, name);

    private static int ExpectBrush(object? value, string hex, string name)
    {
        if (value is ISolidColorBrush brush && brush.Color == Color.Parse(hex))
        {
            Console.WriteLine("PASS " + name);
            return 0;
        }

        Console.Error.WriteLine("FAIL " + name);
        return 1;
    }

    private static int Expect(bool condition, string name)
    {
        if (condition)
        {
            Console.WriteLine("PASS " + name);
            return 0;
        }

        Console.Error.WriteLine("FAIL " + name);
        return 1;
    }
}
