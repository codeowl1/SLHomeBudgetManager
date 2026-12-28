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

    public static decimal YearlyFromPeriod(decimal amount, BudgetPeriod period) => period switch
    {
        BudgetPeriod.Weekly => amount * 52m,
        BudgetPeriod.Fortnightly => amount * 26m,
        BudgetPeriod.Monthly => amount * 12m,
        BudgetPeriod.Yearly => amount,
        _ => amount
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

    public static bool TryParseAmount(string? text, out decimal amount)
    {
        amount = 0m;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        if (trimmed.StartsWith('$'))
        {
            trimmed = trimmed[1..].Trim();
        }

        if (!decimal.TryParse(trimmed, NumberStyles.Number, CurrencyCulture, out amount)
            && !decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
        {
            return false;
        }

        return amount >= 0m;
    }

    public static bool TryParsePeriod(string? text, out BudgetPeriod period)
        => Enum.TryParse(text, ignoreCase: true, out period);
}
