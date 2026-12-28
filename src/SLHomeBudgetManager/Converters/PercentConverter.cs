using System.Globalization;
using Avalonia.Data.Converters;

namespace SLHomeBudgetManager.Converters;

public sealed class PercentConverter : IValueConverter
{
    public static readonly PercentConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            decimal amount => amount.ToString("0.0'%'", CultureInfo.InvariantCulture),
            double amount => amount.ToString("0.0'%'", CultureInfo.InvariantCulture),
            _ => string.Empty
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
