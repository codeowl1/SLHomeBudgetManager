using System.Globalization;
using Avalonia.Data.Converters;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Converters;

public sealed class RemainingColourConverter : IValueConverter
{
    public static readonly RemainingColourConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            decimal amount => RemainingColour.BrushFor(amount),
            double amount => RemainingColour.BrushFor((decimal)amount),
            int amount => RemainingColour.BrushFor(amount),
            _ => RemainingColour.ZeroBrush
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
