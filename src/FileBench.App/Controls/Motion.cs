using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FileBench.App.Controls;

/// <summary>One place for the "reduce motion" rule of Windows: without it, nothing moves.</summary>
public static class Motion
{
    public static bool Enabled => SystemParameters.ClientAreaAnimation;

    public static DoubleAnimation To(double from, double to, int milliseconds, IEasingFunction? easing = null) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = easing ?? new CubicEase { EasingMode = EasingMode.EaseOut },
        };

    /// <summary>Animates one property and leaves the element's own value in charge afterwards.</summary>
    public static void Play(IAnimatable target, DependencyProperty property, double from, double to, int milliseconds, IEasingFunction? easing = null)
    {
        if (!Enabled)
        {
            return;
        }

        var animation = To(from, to, milliseconds, easing);
        animation.FillBehavior = FillBehavior.Stop;
        target.BeginAnimation(property, animation);
    }

    public static void Pulse(FrameworkElement element, double peak, int milliseconds)
    {
        if (!Enabled)
        {
            return;
        }

        var scale = new ScaleTransform();
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        element.RenderTransform = scale;
        var animation = To(1, peak, milliseconds / 2);
        animation.AutoReverse = true;
        animation.FillBehavior = FillBehavior.Stop;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }
}
