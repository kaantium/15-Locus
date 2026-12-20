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

    public static void SetIsOn(DependencyObject element, bool value) => element.SetValue(IsOnProperty, value);

    public static bool GetIsOn(DependencyObject element) => (bool)element.GetValue(IsOnProperty);

    public static void SetKey(DependencyObject element, string value) => element.SetValue(KeyProperty, value);

    public static string GetKey(DependencyObject element) => (string)element.GetValue(KeyProperty);
}
