using System.Globalization;

namespace SLHomeBudgetManager.Models;

public static class MoneyMath
{
    public static readonly CultureInfo CurrencyCulture = CultureInfo.GetCultureInfo("en-US");

    public static decimal WeeklyFromYearly(decimal yearly) => yearly / 52m;

    public static decimal FortnightlyFromYearly(decimal yearly) => yearly / 26m;

    public static decimal MonthlyFromYearly(decimal yearly) => yearly / 12m;

    public static decimal ForPeriod(decimal yearly, BudgetPeriod period) => period switch
    {
        BudgetPeriod.Weekly => WeeklyFromYearly(yearly),
        BudgetPeriod.Fortnightly => FortnightlyFromYearly(yearly),
        BudgetPeriod.Monthly => MonthlyFromYearly(yearly),
        BudgetPeriod.Yearly => yearly,
        _ => yearly
    };

    public static string Format(decimal amount) => amount.ToString("C2", CurrencyCulture);

    public static string FormatPeriod(BudgetPeriod period) => period switch
    {
        BudgetPeriod.Weekly => "Weekly",
        BudgetPeriod.Fortnightly => "Fortnightly",
        BudgetPeriod.Monthly => "Monthly",
        BudgetPeriod.Yearly => "Yearly",
        _ => period.ToString()
    };
}
