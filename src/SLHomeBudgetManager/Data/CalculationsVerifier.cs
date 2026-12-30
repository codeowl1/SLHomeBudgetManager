using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Data;

internal static class CalculationsVerifier
{
    public static int Run()
    {
        var failures = 0;

        try
        {
            failures += VerifyPeriodConversions();
            failures += VerifyItemAndCategoryTotals();
            failures += VerifyRemaining();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL calculations verifier crashed: " + ex.Message);
            failures++;
        }

        if (failures == 0)
        {
            Console.WriteLine("Calculations verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " calculations verification check(s) failed.");
        return 1;
    }

    private static int VerifyPeriodConversions()
    {
        var failures = 0;
        failures += Expect(MoneyMath.YearlyFromPeriod(100m, BudgetPeriod.Weekly) == 5200m, "weekly 100 converts to yearly 5200");
        failures += Expect(MoneyMath.YearlyFromPeriod(100m, BudgetPeriod.Fortnightly) == 2600m, "fortnightly 100 converts to yearly 2600");
        failures += Expect(MoneyMath.YearlyFromPeriod(100m, BudgetPeriod.Monthly) == 1200m, "monthly 100 converts to yearly 1200");
        failures += Expect(MoneyMath.YearlyFromPeriod(100m, BudgetPeriod.Yearly) == 100m, "yearly 100 stays yearly 100");

        failures += Expect(MoneyMath.WeeklyFromYearly(5200m) == 100m, "yearly 5200 converts to weekly 100");
        failures += Expect(MoneyMath.FortnightlyFromYearly(5200m) == 200m, "yearly 5200 converts to fortnightly 200");
        failures += Expect(MoneyMath.MonthlyFromYearly(1200m) == 100m, "yearly 1200 converts to monthly 100");
        failures += Expect(MoneyMath.ForPeriod(1200m, BudgetPeriod.Yearly) == 1200m, "yearly period amount stays yearly");
        failures += Expect(MoneyMath.ForPeriod(5200m, BudgetPeriod.Weekly) == 100m, "for-period weekly matches weekly conversion");
        failures += Expect(MoneyMath.ForPeriod(5200m, BudgetPeriod.Fortnightly) == 200m, "for-period fortnightly matches fortnightly conversion");
        failures += Expect(MoneyMath.ForPeriod(1200m, BudgetPeriod.Monthly) == 100m, "for-period monthly matches monthly conversion");

        failures += Expect(MoneyMath.Format(12.5m) == "$12.50", "format uses en-US currency");
        failures += Expect(MoneyMath.FormatPeriod(BudgetPeriod.Fortnightly) == "Fortnightly", "fortnightly period label");
        failures += Expect(MoneyMath.TryParsePeriod("monthly", out var monthly) && monthly == BudgetPeriod.Monthly, "parse monthly period");
        failures += Expect(!MoneyMath.TryParseAmount("$", out _), "reject bare currency symbol");
        failures += Expect(MoneyMath.TryParseAmount("$1,234.50", out var parsed) && parsed == 1234.50m, "parse currency amount with grouping");
        return failures;
    }

    private static int VerifyItemAndCategoryTotals()
    {
        var failures = 0;
        var snapshot = SampleBudget.Create();
        var living = snapshot.FindCategory(SampleBudget.LivingExpensesId)
            ?? throw new InvalidOperationException("Living Expenses missing.");
        var income = snapshot.FindCategory(SampleBudget.IncomeId)
            ?? throw new InvalidOperationException("Income missing.");

        var weekly = BudgetItem.FromInput("Weekly wage", 100m, BudgetPeriod.Weekly);
        var fortnightly = BudgetItem.FromInput("Fortnightly wage", 200m, BudgetPeriod.Fortnightly);
        var monthly = BudgetItem.FromInput("Monthly wage", 50m, BudgetPeriod.Monthly);
        var yearly = BudgetItem.FromInput("Yearly wage", 600m, BudgetPeriod.Yearly);
        failures += Expect(weekly.YearlyAmount == 5200m, "weekly item stores yearly 5200");
        failures += Expect(fortnightly.YearlyAmount == 5200m, "fortnightly item stores yearly 5200");
        failures += Expect(monthly.YearlyAmount == 600m, "monthly item stores yearly 600");
        failures += Expect(yearly.YearlyAmount == 600m, "yearly item stores yearly 600");
        failures += Expect(weekly.WeeklyAmount == 100m, "weekly item weekly amount");
        failures += Expect(weekly.FortnightlyAmount == 200m, "weekly item fortnightly amount");
        failures += Expect(weekly.MonthlyAmount == 5200m / 12m, "weekly item monthly amount");

        income.AddItem(weekly, subcategoryId: null);
        income.AddItem(fortnightly, subcategoryId: null);
        income.AddItem(monthly, subcategoryId: null);
        income.AddItem(yearly, subcategoryId: null);
        snapshot.Recalculate();

        var expectedIncome = 119_600.00m + 5200m + 5200m + 600m + 600m;
        failures += Expect(income.YearlyAmount == expectedIncome, "income yearly includes all period conversions");
        failures += Expect(snapshot.IncomeYearly == expectedIncome, "snapshot income yearly matches income category");
        failures += Expect(MoneyMath.ForPeriod(snapshot.IncomeYearly, BudgetPeriod.Weekly) == expectedIncome / 52m, "snapshot income weekly is yearly / 52");
        failures += Expect(MoneyMath.ForPeriod(snapshot.IncomeYearly, BudgetPeriod.Fortnightly) == expectedIncome / 26m, "snapshot income fortnightly is yearly / 26");
        failures += Expect(MoneyMath.ForPeriod(snapshot.IncomeYearly, BudgetPeriod.Monthly) == expectedIncome / 12m, "snapshot income monthly is yearly / 12");

        var beforeLiving = living.YearlyAmount;
        living.AddItem(BudgetItem.FromInput("Calc rent", 250m, BudgetPeriod.Monthly), "house-utilities");
        snapshot.Recalculate();
        failures += Expect(living.YearlyAmount == beforeLiving + 3000m, "monthly living item adds 3000 yearly");
        failures += Expect(living.FindSubcategory("house-utilities")!.YearlyAmount >= 3000m, "house utilities subcategory includes the new item");
        return failures;
    }

    private static int VerifyRemaining()
    {
        var failures = 0;
        var snapshot = SampleBudget.Create();
        failures += Expect(snapshot.RemainingYearly == snapshot.IncomeYearly - snapshot.OutgoingYearly, "sample remaining is income minus outgoing");
        failures += Expect(MoneyMath.ForPeriod(snapshot.RemainingYearly, BudgetPeriod.Weekly) == snapshot.RemainingYearly / 52m, "remaining weekly is yearly / 52");
        failures += Expect(MoneyMath.ForPeriod(snapshot.RemainingYearly, BudgetPeriod.Fortnightly) == snapshot.RemainingYearly / 26m, "remaining fortnightly is yearly / 26");
        failures += Expect(MoneyMath.ForPeriod(snapshot.RemainingYearly, BudgetPeriod.Monthly) == snapshot.RemainingYearly / 12m, "remaining monthly is yearly / 12");

        snapshot.FindCategory(SampleBudget.DebtId)!.AddItem(BudgetItem.FromInput("Calc debt", 1000m, BudgetPeriod.Yearly), subcategoryId: null);
        snapshot.Recalculate();
        failures += Expect(snapshot.OutgoingYearly == 118_943.05m + 1000m, "outgoing yearly includes the new debt");
        failures += Expect(snapshot.RemainingYearly == snapshot.IncomeYearly - snapshot.OutgoingYearly, "remaining updates after outgoing change");
        failures += Expect(snapshot.RemainingYearly < 0m, "extra outgoing can make remaining negative");
        return failures;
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
