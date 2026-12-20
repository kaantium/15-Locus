using System.Globalization;

namespace FileBench.App.Presentation;

public static class Formats
{
    public static string Size(long bytes, CultureInfo culture) => bytes switch
    {
        < 1024 => bytes.ToString("N0", culture) + " B",
        < 1024 * 1024 => (bytes / 1024d).ToString("N1", culture) + " KB",
        < 1024L * 1024 * 1024 => (bytes / 1048576d).ToString("N1", culture) + " MB",
        _ => (bytes / 1073741824d).ToString("N1", culture) + " GB",
    };

    public static string Time(DateTime utc, CultureInfo culture) => utc.ToLocalTime().ToString("t", culture);

    public static string DateAndTime(DateTime utc, CultureInfo culture) => utc.ToLocalTime().ToString("g", culture);
}
