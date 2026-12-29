using System.Collections.ObjectModel;
using Avalonia.Media;
using SLHomeBudgetManager.Converters;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.ViewModels;

namespace SLHomeBudgetManager.Data;

internal static class RemainingColourVerifier
{
    public static int Run()
    {
        var failures = 0;
        failures += ExpectBrush(RemainingColour.BrushFor(12.63m), RemainingColour.PositiveHex, "positive remaining is income green");
        failures += ExpectBrush(RemainingColour.BrushFor(-4.20m), RemainingColour.NegativeHex, "negative remaining is outgoing red");
        failures += ExpectBrush(RemainingColour.BrushFor(0m), RemainingColour.ZeroHex, "zero remaining is dark text");
        failures += ExpectBrush(RemainingColour.BrushFor(0.004m), RemainingColour.ZeroHex, "sub-cent positive remaining rounds to zero colour");
        failures += ExpectBrush(RemainingColour.BrushFor(-0.004m), RemainingColour.ZeroHex, "sub-cent negative remaining rounds to zero colour");
        failures += ExpectBrush(RemainingColour.BrushFor(0.005m), RemainingColour.PositiveHex, "half-cent remaining rounds away from zero to positive");
        failures += ExpectBrush(RemainingColour.BrushFor(-0.005m), RemainingColour.NegativeHex, "negative half-cent remaining rounds away from zero to negative");
        failures += Expect(RemainingColour.HexFor(1m) == RemainingColour.PositiveHex, "positive hex matches income green");
        failures += Expect(RemainingColour.HexFor(-1m) == RemainingColour.NegativeHex, "negative hex matches outgoing red");
        failures += Expect(RemainingColour.HexFor(0m) == RemainingColour.ZeroHex, "zero hex matches dark text");

        var converter = RemainingColourConverter.Instance;
        failures += ExpectBrush(converter.Convert(8.5m, typeof(IBrush), null, MoneyMath.CurrencyCulture), RemainingColour.PositiveHex, "converter maps positive to green");
        failures += ExpectBrush(converter.Convert(-8.5m, typeof(IBrush), null, MoneyMath.CurrencyCulture), RemainingColour.NegativeHex, "converter maps negative to red");
        failures += ExpectBrush(converter.Convert(0m, typeof(IBrush), null, MoneyMath.CurrencyCulture), RemainingColour.ZeroHex, "converter maps zero to dark text");

        failures += VerifyDashboardBrushes();

        if (failures == 0)
        {
            Console.WriteLine("Remaining colour verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " remaining colour verification check(s) failed.");
        return 1;
    }

    private static int VerifyDashboardBrushes()
    {
        var failures = 0;
        var snapshot = SampleBudget.Create();
        var dashboard = CreateDashboard(snapshot);

        failures += Expect(snapshot.RemainingYearly > 0m, "sample remaining starts positive");
        failures += ExpectDashboardBrushes(dashboard, RemainingColour.PositiveHex, "sample remaining figures are green");
        failures += Expect(
            dashboard.SurplusNote == "Weekly surplus " + dashboard.Remaining.WeeklyText + " · yearly surplus " + dashboard.Remaining.YearlyText + ". Income covers outgoing with a small buffer.",
            "positive remaining subtitle keeps surplus wording");
        failures += Expect(
            RemainingColour.FormatSummaryNote(12.63m, 656.95m) == "Weekly surplus $12.63 · yearly surplus $656.95. Income covers outgoing with a small buffer.",
            "positive summary note uses surplus wording");

        dashboard.ApplyPeriod(BudgetPeriod.Yearly);
        failures += ExpectBrush(dashboard.RemainingHeroBrush, RemainingColour.PositiveHex, "yearly hero stays green on sample data");
        dashboard.ApplyPeriod(BudgetPeriod.Weekly);

        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        living.AddItem(BudgetItem.FromInput("Verifier Deficit", 10_000m, BudgetPeriod.Yearly), "house-utilities");
        snapshot.Recalculate();
        dashboard.Refresh();
        failures += Expect(snapshot.RemainingYearly < 0m, "added outgoing makes remaining negative");
        failures += ExpectDashboardBrushes(dashboard, RemainingColour.NegativeHex, "negative remaining figures are red");
        failures += Expect(
            dashboard.SurplusNote == "Weekly shortfall " + MoneyMath.Format(Math.Abs(dashboard.Remaining.WeeklyAmount))
                + " · yearly shortfall " + MoneyMath.Format(Math.Abs(dashboard.Remaining.YearlyAmount))
                + ". Outgoing is higher than income.",
            "negative remaining subtitle uses shortfall wording without a minus sign");
        failures += Expect(
            dashboard.SurplusNote.Contains('-', StringComparison.Ordinal) == false,
            "negative remaining subtitle omits minus signs");
        failures += Expect(
            RemainingColour.FormatSummaryNote(-179.67m, -9343.05m) == "Weekly shortfall $179.67 · yearly shortfall $9,343.05. Outgoing is higher than income.",
            "negative summary note uses shortfall wording");

        dashboard.ApplyPeriod(BudgetPeriod.Monthly);
        failures += ExpectBrush(dashboard.RemainingHeroBrush, RemainingColour.NegativeHex, "monthly hero turns red when remaining is negative");

        snapshot.ZeroAllAmounts();
        dashboard.Refresh();
        failures += Expect(snapshot.RemainingYearly == 0m, "zeroed budget remaining is zero");
        failures += ExpectDashboardBrushes(dashboard, RemainingColour.ZeroHex, "zero remaining figures are dark text");
        failures += Expect(dashboard.SurplusNote == "Income exactly covers outgoing.", "zero remaining subtitle says income exactly covers outgoing");
        failures += Expect(RemainingColour.FormatSummaryNote(0m, 0m) == "Income exactly covers outgoing.", "zero summary note is exact-cover wording");
        failures += Expect(RemainingColour.FormatSummaryNote(0.004m, 0.004m) == "Income exactly covers outgoing.", "sub-cent remaining summary note rounds to zero wording");

        dashboard.ApplyPeriod(BudgetPeriod.Fortnightly);
        failures += ExpectBrush(dashboard.RemainingHeroBrush, RemainingColour.ZeroHex, "fortnightly hero stays dark when remaining is zero");
        return failures;
    }

    private static DashboardViewModel CreateDashboard(BudgetSnapshot snapshot)
    {
        var open = new RelayCommand(_ => { });
        var periods = new ObservableCollection<PeriodOptionViewModel>
        {
            new(BudgetPeriod.Weekly, open),
            new(BudgetPeriod.Fortnightly, open),
            new(BudgetPeriod.Monthly, open),
            new(BudgetPeriod.Yearly, open)
        };
        return new DashboardViewModel(snapshot, open, open, periods);
    }

    private static int ExpectDashboardBrushes(DashboardViewModel dashboard, string hex, string name)
    {
        var failures = 0;
        failures += ExpectBrush(dashboard.RemainingHeroBrush, hex, name + " (hero)");
        failures += ExpectBrush(dashboard.Remaining.FortnightlyBrush, hex, name + " (card fortnightly)");
        failures += ExpectBrush(dashboard.Remaining.MonthlyBrush, hex, name + " (card monthly)");
        failures += ExpectBrush(dashboard.Remaining.YearlyBrush, hex, name + " (card yearly)");
        failures += ExpectBrush(dashboard.RemainingRow.WeeklyBrush, hex, name + " (row weekly)");
        failures += ExpectBrush(dashboard.RemainingRow.FortnightlyBrush, hex, name + " (row fortnightly)");
        failures += ExpectBrush(dashboard.RemainingRow.MonthlyBrush, hex, name + " (row monthly)");
        failures += ExpectBrush(dashboard.RemainingRow.YearlyBrush, hex, name + " (row yearly)");
        return failures == 0 ? 0 : failures;
    }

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
