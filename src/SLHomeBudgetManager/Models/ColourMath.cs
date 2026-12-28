using Avalonia.Media;

namespace SLHomeBudgetManager.Models;

public static class ColourMath
{
    public const double PulseDarkenAmount = 0.20;

    public static Color Darken(Color colour, double amount = PulseDarkenAmount)
    {
        var factor = 1d - Math.Clamp(amount, 0d, 1d);
        return Color.FromRgb(
            ScaleChannel(colour.R, factor),
            ScaleChannel(colour.G, factor),
            ScaleChannel(colour.B, factor));
    }

    public static IBrush DarkenBrush(string hex, double amount = PulseDarkenAmount)
    {
        var colour = Color.Parse(hex);
        return new SolidColorBrush(Darken(colour, amount));
    }

    public static IBrush DarkenBrush(IBrush brush, double amount = PulseDarkenAmount)
    {
        if (brush is ISolidColorBrush solid)
        {
            return new SolidColorBrush(Darken(solid.Color, amount));
        }

        return brush;
    }

    private static byte ScaleChannel(byte channel, double factor)
        => (byte)Math.Clamp((int)Math.Round(channel * factor), 0, 255);
}
