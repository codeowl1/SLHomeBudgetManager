using Avalonia.Media;

namespace SLHomeBudgetManager.Models;

/// <summary>
/// Maps a Total Remaining amount to the dashboard figure colour after rounding to cents.
/// Positive uses the Total Income green, negative uses the Total Outgoing red,
/// and a displayed zero uses the normal dark money text colour.
/// </summary>
public static class RemainingColour
{
    public const string PositiveHex = "#1F8A4C";
    public const string NegativeHex = "#C23B3B";
    public const string ZeroHex = "#1C2830";

    public static readonly IBrush PositiveBrush = Brush.Parse(PositiveHex);
    public static readonly IBrush NegativeBrush = Brush.Parse(NegativeHex);
    public static readonly IBrush ZeroBrush = Brush.Parse(ZeroHex);

    public static decimal RoundToCents(decimal amount)
        => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static IBrush BrushFor(decimal amount)
    {
        var rounded = RoundToCents(amount);
        if (rounded > 0m)
        {
            return PositiveBrush;
        }

        if (rounded < 0m)
        {
            return NegativeBrush;
        }

        return ZeroBrush;
    }

    public static string HexFor(decimal amount)
    {
        var rounded = RoundToCents(amount);
        if (rounded > 0m)
        {
            return PositiveHex;
        }

        if (rounded < 0m)
        {
            return NegativeHex;
        }

        return ZeroHex;
    }

    public static string FormatSummaryNote(decimal weeklyRemaining, decimal yearlyRemaining)
    {
        var yearlyRounded = RoundToCents(yearlyRemaining);
        if (yearlyRounded > 0m)
        {
            return "Weekly surplus " + MoneyMath.Format(weeklyRemaining)
                + " · yearly surplus " + MoneyMath.Format(yearlyRemaining)
                + ". Income covers outgoing with a small buffer.";
        }

        if (yearlyRounded < 0m)
        {
            return "Weekly shortfall " + MoneyMath.Format(Math.Abs(weeklyRemaining))
                + " · yearly shortfall " + MoneyMath.Format(Math.Abs(yearlyRemaining))
                + ". Outgoing is higher than income.";
        }

        return "Income exactly covers outgoing.";
    }
}
