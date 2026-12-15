using System.Globalization;
using Avalonia.Data.Converters;

namespace Fortrek.App.Infrastructure;

/// <summary>Maps DPI to a logarithmic slider position so low values are easy to pick.</summary>
public sealed class LogScaleConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Math.Log(Math.Max(1, System.Convert.ToDouble(value, culture)));

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (int)Math.Round(Math.Exp(System.Convert.ToDouble(value, culture)));
}

public sealed class BoolToOpacityConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? 1.0 : 0.35;
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Battery percent → bar width fraction of the parameter (max width).</summary>
public sealed class PercentToWidthConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var max = System.Convert.ToDouble(parameter, CultureInfo.InvariantCulture);
        return value is int p ? Math.Max(2, max * Math.Clamp(p, 0, 100) / 100.0) : 0.0;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>True when the bound integer equals the parameter (page visibility).</summary>
public sealed class IntEqualsConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int i && int.TryParse(parameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) && i == p;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>True when the bound number is zero (empty-list hints).</summary>
public sealed class IsZeroConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int i && i == 0;
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Picks the first or second text of "A|B" depending on a bool.</summary>
public sealed class BoolToTextConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var parts = (parameter?.ToString() ?? "").Split('|');
        return value is true ? parts.ElementAtOrDefault(1) : parts.ElementAtOrDefault(0);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
