using System.Globalization;
using System.Windows.Data;

namespace HandheldLauncher.Controls;

public sealed class NullToFalse : IValueConverter
{
    public static readonly NullToFalse Instance = new();
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value != null;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}
