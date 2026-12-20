using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FileBench.App.Controls;

/// <summary>One place for the "reduce motion" rule of Windows: without it, nothing moves.</summary>
public static class Motion
{
    public static bool Enabled => SystemParameters.ClientAreaAnimation && !Reduced;

    /// <summary>Chosen in the settings; Windows' own "no animations" counts regardless.</summary>
    public static bool Reduced { get; set; }

    /// <summary>What pointing at a decision button previews: move, link, hold or ignore.</summary>
    public static readonly DependencyProperty PeekProperty = DependencyProperty.RegisterAttached(
        "Peek", typeof(string), typeof(Motion), new PropertyMetadata(""));

    /// <summary>The button gives way a little while it is held down.</summary>
    public static readonly DependencyProperty PressProperty = DependencyProperty.RegisterAttached(
        "Press", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnPress));

    public static void SetPeek(DependencyObject element, string value) => element.SetValue(PeekProperty, value);

    public static string GetPeek(DependencyObject element) => (string)element.GetValue(PeekProperty);

    public static void SetPress(DependencyObject element, bool value) => element.SetValue(PressProperty, value);

    public static bool GetPress(DependencyObject element) => (bool)element.GetValue(PressProperty);

    private static void OnPress(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not true)
        {
            return;
        }

        element.PreviewMouseLeftButtonDown += (_, _) => Squeeze(element, 0.95);
        element.PreviewMouseLeftButtonUp += (_, _) => Squeeze(element, 1);
        element.MouseLeave += (_, _) => Squeeze(element, 1);
        element.PreviewKeyDown += (_, k) =>
        {
            if (k.Key is System.Windows.Input.Key.Space or System.Windows.Input.Key.Enter)
            {
                Squeeze(element, 0.95);
            }
        };
        element.PreviewKeyUp += (_, _) => Squeeze(element, 1);
        element.LostKeyboardFocus += (_, _) => Squeeze(element, 1);
    }

    private static void Squeeze(FrameworkElement element, double to)
    {
        if (element.RenderTransform is not ScaleTransform { IsFrozen: false } scale)
        {
            if (to == 1 || !Enabled)
            {
                return;
            }

            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.RenderTransform = scale = new ScaleTransform();
        }

        scale.BeginAnimation(ScaleTransform.ScaleXProperty, To(scale.ScaleX, to, 120));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, To(scale.ScaleY, to, 120));
    }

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
