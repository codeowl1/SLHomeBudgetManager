using System.Globalization;
using Avalonia.Data.Converters;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Converters;

public sealed class CurrencyConverter : IValueConverter
{
    public static readonly CurrencyConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            decimal amount => MoneyMath.Format(amount),
            double amount => MoneyMath.Format((decimal)amount),
            int amount => MoneyMath.Format(amount),
            _ => string.Empty
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
