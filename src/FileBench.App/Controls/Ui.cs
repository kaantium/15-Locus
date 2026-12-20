using System.Windows;

namespace FileBench.App.Controls;

/// <summary>Small values the button templates need.</summary>
public static class Ui
{
    /// <summary>Current view on the rail, recommended choice in the decision bar.</summary>
    public static readonly DependencyProperty IsOnProperty = DependencyProperty.RegisterAttached(
        "IsOn", typeof(bool), typeof(Ui), new PropertyMetadata(false));

    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
        "Key", typeof(string), typeof(Ui), new PropertyMetadata(""));

    /// <summary>(recommended, key) to the key to show: only the recommended button carries its letter.</summary>
    public static readonly System.Windows.Data.IMultiValueConverter KeyWhenRecommended = new Recommended();

    private sealed class Recommended : System.Windows.Data.IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            values is [true, string key] ? key : "";

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }

    public static void SetIsOn(DependencyObject element, bool value) => element.SetValue(IsOnProperty, value);

    public static bool GetIsOn(DependencyObject element) => (bool)element.GetValue(IsOnProperty);

    public static void SetKey(DependencyObject element, string value) => element.SetValue(KeyProperty, value);

    public static string GetKey(DependencyObject element) => (string)element.GetValue(KeyProperty);
}
