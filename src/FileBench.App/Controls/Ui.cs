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

    /// <summary>A choice drawn as a thin row: offered, but not suggested.</summary>
    public static readonly DependencyProperty IsSlimProperty = DependencyProperty.RegisterAttached(
        "IsSlim", typeof(bool), typeof(Ui), new PropertyMetadata(false));

    public static void SetIsSlim(DependencyObject element, bool value) => element.SetValue(IsSlimProperty, value);

    public static bool GetIsSlim(DependencyObject element) => (bool)element.GetValue(IsSlimProperty);

    /// <summary>Pressed, for a button that Windows treats as part of its frame.</summary>
    public static readonly DependencyProperty IsHeldProperty = DependencyProperty.RegisterAttached(
        "IsHeld", typeof(bool), typeof(Ui), new PropertyMetadata(false));

    public static void SetIsHeld(DependencyObject element, bool value) => element.SetValue(IsHeldProperty, value);

    public static bool GetIsHeld(DependencyObject element) => (bool)element.GetValue(IsHeldProperty);

    public static void SetIsOn(DependencyObject element, bool value) => element.SetValue(IsOnProperty, value);

    public static bool GetIsOn(DependencyObject element) => (bool)element.GetValue(IsOnProperty);

    public static void SetKey(DependencyObject element, string value) => element.SetValue(KeyProperty, value);

    public static string GetKey(DependencyObject element) => (string)element.GetValue(KeyProperty);
}
