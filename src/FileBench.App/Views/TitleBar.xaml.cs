using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using FileBench.App.Controls;
using FileBench.App.Localization;

namespace FileBench.App.Views;

/// <summary>The title bar and its window buttons.</summary>
public partial class TitleBar : UserControl
{
    private const int WindowStyleIndex = -16;
    private const int SystemMenu = 0x00080000;
    private const int HitTest = 0x0084;
    private const int PointerMove = 0x00A0;
    private const int ButtonDown = 0x00A1;
    private const int ButtonUp = 0x00A2;
    private const int DoubleClick = 0x00A3;
    private const int PointerLeft = 0x02A2;
    private const int MaximizeArea = 9;

    private Window? _window;

    public TitleBar()
    {
        InitializeComponent();

        // The glyphs answer the pointer: the line dips, the square grows, the cross turns.
        Answer(MinimizeButton, UIElement.IsMouseOverProperty, hot =>
        {
            var shift = Transform<TranslateTransform>(MinimizeGlyph);
            Move(shift, TranslateTransform.YProperty, shift.Y, hot ? 2 : 0);
        });
        Answer(MaximizeButton, UIElement.IsMouseOverProperty, Grow);
        Answer(MaximizeButton, Ui.IsOnProperty, Grow);
        Answer(CloseButton, UIElement.IsMouseOverProperty, hot =>
        {
            var turn = Transform<RotateTransform>(CloseGlyph);
            Move(turn, RotateTransform.AngleProperty, turn.Angle, hot ? 90 : 0);
        });
    }

    public void Attach(Window window)
    {
        _window = window;
        Loc.Instance.PropertyChanged += OnTextsChanged;
        window.StateChanged += (_, _) => ShowState();
        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;

            // With the frame drawn into the window Windows would paint its own caption buttons under these ones.
            SetWindowLongPtr(handle, WindowStyleIndex, GetWindowLongPtr(handle, WindowStyleIndex) & ~(nint)SystemMenu);
            HwndSource.FromHwnd(handle)?.AddHook(Hook);
            ShowState();
        };
        window.Closed += (_, _) => Loc.Instance.PropertyChanged -= OnTextsChanged;
        ShowState();
    }

    private void Grow(bool hot)
    {
        var scale = Transform<ScaleTransform>(MaximizeGlyph);
        var to = hot ? 1.14 : 1;
        Move(scale, ScaleTransform.ScaleXProperty, scale.ScaleX, to);
        Move(scale, ScaleTransform.ScaleYProperty, scale.ScaleY, to);
    }

    private static void Answer(Button button, DependencyProperty property, Action<bool> answer) =>
        DependencyPropertyDescriptor.FromProperty(property, typeof(Button))
            .AddValueChanged(button, (_, _) => answer((bool)button.GetValue(property)));

    private static T Transform<T>(UIElement element) where T : Transform, new()
    {
        if (element.RenderTransform is not T { IsFrozen: false } transform)
        {
            element.RenderTransform = transform = new T();
        }

        return transform;
    }

    private static void Move(Animatable target, DependencyProperty property, double from, double to)
    {
        target.BeginAnimation(property, null);
        target.SetValue(property, to);
        Motion.Play(target, property, from, to, 200);
    }

    private void OnTextsChanged(object? sender, PropertyChangedEventArgs e) => ShowState();

    private void ShowState()
    {
        var maximized = _window!.WindowState == WindowState.Maximized;
        MaximizeGlyph.Data = Geometry.Parse(maximized
            ? "M2,4.5 H7.5 V10 H2 Z M4.5,4.5 V2 H10 V7.5 H7.5"
            : "M3.9,1.5 H8.1 A2.4,2.4 0 0 1 10.5,3.9 V8.1 A2.4,2.4 0 0 1 8.1,10.5 H3.9 A2.4,2.4 0 0 1 1.5,8.1 V3.9 A2.4,2.4 0 0 1 3.9,1.5 Z");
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

    // Windows 11 shows its snap layouts when it is told the pointer is on the maximize button. That area then
    // belongs to the frame, so its hover, press and click are handled here.
    private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (message)
        {
            case HitTest when MaximizeButton.IsVisible:
                var position = unchecked((int)lParam.ToInt64());
                var point = MaximizeButton.PointFromScreen(new Point((short)position, (short)(position >> 16)));
                if (new Rect(MaximizeButton.RenderSize).Contains(point))
                {
                    handled = true;
                    return MaximizeArea;
                }

                Release();
                break;
            case PointerMove:
                if (wParam == MaximizeArea)
                {
                    Ui.SetIsOn(MaximizeButton, true);
                }
                else
                {
                    Release();
                }

                break;
            case ButtonDown or DoubleClick when wParam == MaximizeArea:
                Ui.SetIsHeld(MaximizeButton, true);
                handled = true;
                break;
            case ButtonUp when wParam == MaximizeArea:
                handled = true;
                if (Ui.GetIsHeld(MaximizeButton))
                {
                    Release();
                    OnMaximize(this, new RoutedEventArgs());
                }

                break;
            case PointerLeft:
                Release();
                break;
        }

        return IntPtr.Zero;
    }

    private void Release()
    {
        Ui.SetIsOn(MaximizeButton, false);
        Ui.SetIsHeld(MaximizeButton, false);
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
