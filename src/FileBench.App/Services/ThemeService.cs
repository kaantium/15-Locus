using System.Windows;
using FileBench.App.Mvvm;
using Microsoft.Win32;

namespace FileBench.App.Services;

/// <summary>Follows the Windows app theme until the user picks one; high contrast always wins.</summary>
public sealed class ThemeService : ObservableObject, IDisposable
{
    private readonly Application _application;
    private bool? _chosenDark;

    public ThemeService(Application application, bool? dark = null)
    {
        _application = application;
        _chosenDark = dark;
        Apply();
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    public bool IsDark => _chosenDark ?? SystemUsesDark();

    public event EventHandler? Changed;

    /// <summary>Null follows Windows.</summary>
    public bool? Choice => _chosenDark;

    public void Choose(bool? dark)
    {
        _chosenDark = dark;
        Apply();
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        _application.Dispatcher.BeginInvoke(Apply);

    private void Apply()
    {
        var name = SystemParameters.HighContrast ? "HighContrast" : IsDark ? "Dark" : "Light";
        // The theme dictionary is always the first one.
        _application.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"/FileBench.App;component/Themes/{name}.xaml", UriKind.Relative),
        };
        Raise(nameof(IsDark));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public static bool SystemUsesDark() => Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
        "AppsUseLightTheme", 1) is 0;
}
