using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace FileBench.App.Services;

/// <summary>Mica behind the window on Windows 11 22H2 and later; a flat background elsewhere.</summary>
public static class WindowBackdrop
{
    private const int UseImmersiveDarkMode = 20;
    private const int SystemBackdropType = 38;
    private const int MainWindowBackdrop = 2;
    private const int NoBackdrop = 1;

    public static void Apply(Window window, bool dark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || HwndSource.FromHwnd(handle) is not { CompositionTarget: { } target })
        {
            return;
        }

        var darkValue = dark ? 1 : 0;
        DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref darkValue, sizeof(int));

        var mica = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) && !SystemParameters.HighContrast;
        var type = mica ? MainWindowBackdrop : NoBackdrop;
        mica = DwmSetWindowAttribute(handle, SystemBackdropType, ref type, sizeof(int)) == 0 && mica;
        var margins = new Margins(mica ? -1 : 0);
        mica = DwmExtendFrameIntoClientArea(handle, ref margins) == 0 && mica;

        if (mica)
        {
            target.BackgroundColor = Colors.Transparent;
            // The theme colour stays mostly opaque over Mica; bare light Mica is too pale to separate the panels.
            window.SetResourceReference(Window.BackgroundProperty, "Brush.Backdrop");
        }
        else
        {
            window.SetResourceReference(Window.BackgroundProperty, "Brush.Bg");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins(int all)
    {
        public int Left = all;
        public int Right = all;
        public int Top = all;
        public int Bottom = all;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
}
