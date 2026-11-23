using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Fortrek.App.Infrastructure;

/// <summary>Maps DPI to a logarithmic slider position so low values are easy to pick.</summary>
public sealed class LogScaleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        Math.Log(System.Convert.ToDouble(value, culture));

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        (int)Math.Round(Math.Exp(System.Convert.ToDouble(value, culture)));
}

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class BoolToOpacityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? 1.0 : 0.35;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Battery percent → bar width fraction of the parameter (max width).</summary>
public sealed class PercentToWidthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var max = System.Convert.ToDouble(parameter, CultureInfo.InvariantCulture);
        return value is int p ? Math.Max(2, max * Math.Clamp(p, 0, 100) / 100.0) : 0.0;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
