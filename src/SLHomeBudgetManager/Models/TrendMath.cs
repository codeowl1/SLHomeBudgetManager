using System.Globalization;

namespace SLHomeBudgetManager.Models;

public static class TrendMath
{
    public static decimal DollarDelta(decimal fromAmount, decimal toAmount) => toAmount - fromAmount;

    public static decimal? PercentDelta(decimal fromAmount, decimal toAmount)
    {
        if (fromAmount == 0m)
        {
            return toAmount == 0m ? 0m : null;
        }

        return (toAmount - fromAmount) / fromAmount * 100m;
    }

    public static string FormatDollarDelta(decimal delta)
    {
        var formatted = MoneyMath.Format(Math.Abs(delta));
        if (delta > 0m)
        {
            return "+" + formatted;
        }

        if (delta < 0m)
        {
            return "-" + formatted;
        }

        return formatted;
    }

    public static string FormatPercentDelta(decimal? percent)
    {
        if (percent is null)
        {
            return "n/a";
        }

        var value = percent.Value;
        var formatted = Math.Abs(value).ToString("0.0", CultureInfo.InvariantCulture) + "%";
        if (value > 0m)
        {
            return "+" + formatted;
        }

        if (value < 0m)
        {
            return "-" + formatted;
        }

        return formatted;
    }

    public static string FormatSignedChange(decimal fromAmount, decimal toAmount)
        => FormatDollarDelta(DollarDelta(fromAmount, toAmount))
            + "  "
            + FormatPercentDelta(PercentDelta(fromAmount, toAmount));
}
