using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using FileBench.App.Controls;
using FileBench.App.Localization;
using FileBench.App.Services;

namespace FileBench.App.Views;

/// <summary>The title bar: language and theme lists and the window buttons.</summary>
public partial class TitleBar : UserControl
{
    private const int WindowStyle = -16;
    private const int SystemMenu = 0x00080000;
    private const int HitTest = 0x0084;
    private const int ButtonDown = 0x00A1;
    private const int ButtonUp = 0x00A2;
    private const int PointerLeft = 0x02A2;
    private const int MaximizeArea = 9;

    private Window? _window;
    private ThemeService? _theme;
    private ContextMenu? _menu;

    public TitleBar() => InitializeComponent();

    public bool IsMenuOpen => _menu?.IsOpen == true;

    public void Attach(Window window, ThemeService theme)
    {
        (_window, _theme) = (window, theme);
        theme.Changed += OnChanged;
        Loc.Instance.PropertyChanged += OnTextsChanged;
        window.StateChanged += (_, _) => ShowState();
        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;

            // With the frame drawn into the window Windows would paint its own caption buttons under these ones.
            SetWindowLongPtr(handle, WindowStyle, GetWindowLongPtr(handle, WindowStyle) & ~(nint)SystemMenu);
            HwndSource.FromHwnd(handle)?.AddHook(Hook);
            ShowState();
        };
        window.Closed += (_, _) =>
        {
            theme.Changed -= OnChanged;
            Loc.Instance.PropertyChanged -= OnTextsChanged;
        };
        Show();
    }

    private void OnChanged(object? sender, EventArgs e) => Show();

    private void OnTextsChanged(object? sender, PropertyChangedEventArgs e) => Show();

    private void Show()
    {
        var loc = Loc.Instance;
        LanguageText.Text = $"{loc["LanguageHeader"]}: {LanguageName(loc.IsTurkish)}";
        ThemeText.Text = $"{loc["ThemeHeader"]}: {loc[_theme!.IsDark ? "ThemeDark" : "ThemeLight"]}";
        AutomationProperties.SetName(LanguageButton, LanguageText.Text);
        AutomationProperties.SetName(ThemeButton, ThemeText.Text);
        ShowState();
    }

    private void ShowState()
    {
        var maximized = _window!.WindowState == WindowState.Maximized;
        MaximizeButton.Tag = Geometry.Parse(maximized ? "M0,3 H7 V10 H0 Z M3,3 V0 H10 V7 H7" : "M0,0 H10 V10 H0 Z");
        var name = Loc.Instance[maximized ? "Restore" : "Maximize"];
        AutomationProperties.SetName(MaximizeButton, name);
        MaximizeButton.ToolTip = name;

        // A maximized window hangs over the screen edges by the width of its frame.
        if (_window.Content is FrameworkElement content)
        {
            var handle = new WindowInteropHelper(_window).Handle;
            var dpi = handle == IntPtr.Zero ? 96u : GetDpiForWindow(handle);
            var frame = (GetSystemMetricsForDpi(32, dpi) + GetSystemMetricsForDpi(92, dpi)) * 96.0 / dpi;
            content.Margin = new Thickness(maximized ? frame : 0);
        }
    }

    // Language names are written in their own language.
    private static string LanguageName(bool turkish) => turkish ? "Türkçe" : "English";

    private void OnLanguageList(object sender, RoutedEventArgs e)
    {
        var loc = Loc.Instance;
        Open(LanguageButton,
            (loc["FollowWindows"], LanguageName(Loc.SystemLanguage == "tr"), loc.FollowsSystem, loc.UseSystemLanguage),
            (LanguageName(true), "", !loc.FollowsSystem && loc.IsTurkish, () => loc.SetLanguage("tr")),
            (LanguageName(false), "", !loc.FollowsSystem && !loc.IsTurkish, () => loc.SetLanguage("en")));
    }

    private void OnThemeList(object sender, RoutedEventArgs e)
    {
        var loc = Loc.Instance;
        var theme = _theme!;
        var system = loc[ThemeService.SystemUsesDark() ? "ThemeDark" : "ThemeLight"];
        Open(ThemeButton,
            (loc["FollowWindows"], system, theme.Choice is null, () => theme.Choose(null)),
            (loc["ThemeLight"], "", theme.Choice == false, () => theme.Choose(false)),
            (loc["ThemeDark"], "", theme.Choice == true, () => theme.Choose(true)));
    }

    private void Open(Button button, params (string Label, string Note, bool Checked, Action Apply)[] choices)
    {
        var menu = _menu = new ContextMenu
        {
            Style = (Style)FindResource("Menu.List"),
            PlacementTarget = button,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 6,
        };
        MenuItem? current = null;
        foreach (var (label, note, isChecked, apply) in choices)
        {
            var text = new StackPanel { Children = { new TextBlock { Text = label } } };
            if (note.Length > 0)
            {
                var small = new TextBlock { Text = note, FontSize = 11, FontWeight = FontWeights.Normal };
                small.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Mute");
                text.Children.Add(small);
            }

            var item = new MenuItem
            {
                Header = text,
                IsCheckable = true,
                IsChecked = isChecked,
                Style = (Style)FindResource("Menu.Choice"),
            };
            AutomationProperties.SetName(item, note.Length > 0 ? $"{label}, {note}" : label);
            item.Click += (_, _) => apply();
            menu.Items.Add(item);
            current = isChecked ? item : current;
        }

        menu.Opened += (_, _) => (current ?? (MenuItem)menu.Items[0]).Focus();
        menu.Closed += (_, _) => button.Focus();
        menu.IsOpen = true;
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(_window!);

    private void OnMaximize(object sender, RoutedEventArgs e)
    {
        if (_window!.WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(_window);
        }
        else
        {
            SystemCommands.MaximizeWindow(_window);
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(_window!);

    // Windows 11 shows its snap layouts when it is told the pointer is on the maximize button.
    private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (message)
        {
            case HitTest when MaximizeButton.IsVisible:
                var position = unchecked((int)lParam.ToInt64());
                var point = MaximizeButton.PointFromScreen(new Point((short)position, (short)(position >> 16)));
                var over = new Rect(MaximizeButton.RenderSize).Contains(point);
                Ui.SetIsOn(MaximizeButton, over);
                if (over)
                {
                    handled = true;
                    return MaximizeArea;
                }

                break;
            case ButtonDown when wParam == MaximizeArea:
                handled = true;
                break;
            case ButtonUp when wParam == MaximizeArea:
                handled = true;
                OnMaximize(this, new RoutedEventArgs());
                break;
            case PointerLeft:
                Ui.SetIsOn(MaximizeButton, false);
                break;
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(IntPtr window, int index, nint value);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);
}
