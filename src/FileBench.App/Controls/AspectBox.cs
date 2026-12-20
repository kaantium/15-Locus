using System.Windows;
using System.Windows.Controls;

namespace FileBench.App.Controls;

/// <summary>Gives its child the largest centred 640:420 rectangle that fits.</summary>
public sealed class AspectBox : Decorator
{
    private const double Ratio = 640d / 420;
    private const double MaxBoxWidth = 860;

    protected override Size MeasureOverride(Size constraint)
    {
        var box = Fit(constraint);
        Child?.Measure(box);
        return new Size(box.Width, box.Height);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var box = Fit(arrangeSize);
        Child?.Arrange(new Rect(
            (arrangeSize.Width - box.Width) / 2, (arrangeSize.Height - box.Height) / 2, box.Width, box.Height));
        return arrangeSize;
    }

    private static Size Fit(Size available)
    {
        var width = Math.Min(available.Width, MaxBoxWidth);
        var height = double.IsInfinity(available.Height) ? width / Ratio : available.Height;
        width = Math.Min(width, height * Ratio);
        return double.IsInfinity(width) ? new Size(640, 420) : new Size(width, width / Ratio);
    }
}
