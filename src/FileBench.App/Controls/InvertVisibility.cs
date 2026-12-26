using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace FileBench.App.Controls;

/// <summary>Visible when the bound value is false; collapsed when it is true.</summary>
public sealed class InvertVisibility : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
