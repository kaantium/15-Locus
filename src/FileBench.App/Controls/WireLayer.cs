using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using FileBench.App.Localization;
using FileBench.App.ViewModels;

namespace FileBench.App.Controls;

/// <summary>
/// The "ray": a thin line from the selected row to the file card and on to the suggested collections.
/// Decoration only; the same facts are written on the cards. Endpoints are measured from the layout.
/// </summary>
public sealed class WireLayer : FrameworkElement
{
    public static readonly DependencyProperty AnchorProperty = DependencyProperty.RegisterAttached(
        "Anchor", typeof(string), typeof(WireLayer), new PropertyMetadata(""));

    public static readonly DependencyProperty InkProperty = Brushed(nameof(Ink));
    public static readonly DependencyProperty AccentProperty = Brushed(nameof(Accent));
    public static readonly DependencyProperty AccentHaloProperty = Brushed(nameof(AccentHalo));
    public static readonly DependencyProperty LinkProperty = Brushed(nameof(Link));
    public static readonly DependencyProperty LinkHaloProperty = Brushed(nameof(LinkHalo));
    public static readonly DependencyProperty MutedProperty = Brushed(nameof(Muted));
    public static readonly DependencyProperty SurfaceProperty = Brushed(nameof(Surface));
    public static readonly DependencyProperty OnAccentProperty = Brushed(nameof(OnAccent));
    public static readonly DependencyProperty OnLinkProperty = Brushed(nameof(OnLink));

    private static readonly DependencyProperty RevealProperty = DependencyProperty.Register(
        "Reveal", typeof(double), typeof(WireLayer),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));

    private Line[] _lines = [];
    private Carried? _carried;
    private bool _alive = true;
    private string _peek = "";
    private object? _shownFor;

    public WireLayer()
    {
        IsHitTestVisible = false;
        SetResourceReference(InkProperty, "Brush.Ink");
        SetResourceReference(AccentProperty, "Brush.Accent");
        SetResourceReference(AccentHaloProperty, "Brush.AccentHalo");
        SetResourceReference(LinkProperty, "Brush.Link");
        SetResourceReference(LinkHaloProperty, "Brush.LinkHalo");
        SetResourceReference(MutedProperty, "Brush.Control");
        SetResourceReference(SurfaceProperty, "Brush.Surface");
        SetResourceReference(OnAccentProperty, "Brush.OnAccent");
        SetResourceReference(OnLinkProperty, "Brush.OnLink");
        LayoutUpdated += (_, _) => Measure();
    }

    private enum Stroke
    {
        Feed,
        Move,
        Link,
        Maybe,
    }

    private readonly record struct Line(Stroke Style, Point From, Point To, string Verb);

    /// <summary>A file held by the pointer: its ray runs from the row to it, and on to the zone under it.</summary>
    private sealed record Carried(Point Cursor, FrameworkElement? Zone, DropKind Kind);

    /// <summary>The bead runs only while the window is in front.</summary>
    public bool Alive
    {
        set
        {
            _alive = value;
            InvalidateVisual();
        }
    }

    /// <summary>Which decision is being pointed at: its line thickens, or all of them fade.</summary>
    public string Peek
    {
        set
        {
            _peek = value;
            Opacity = value is "hold" or "ignore" ? 0.15 : 1;
            InvalidateVisual();
        }
    }

    public void Hold(Point cursor, FrameworkElement? zone, DropKind kind)
    {
        _carried = new Carried(cursor, zone, kind);
        InvalidateVisual();
    }

    public void Release()
    {
        _carried = null;
        InvalidateVisual();
    }

    /// <summary>The first anchored element of that name; for nodes, the one of the given collection.</summary>
    public FrameworkElement? Anchored(string name, Guid? collection = null)
    {
        var found = new List<FrameworkElement>();
        if (Root is not null)
        {
            Find(Root, found);
        }

        return found.FirstOrDefault(a => GetAnchor(a) == name
            && (collection is null || (a.DataContext as StationViewModel)?.Id == collection));
    }

    public static PathGeometry Curve(Point from, Point to)
    {
        var bend = (to.X - from.X) * 0.55;
        var figure = new PathFigure { StartPoint = from };
        figure.Segments.Add(new BezierSegment(new Point(from.X + bend, from.Y), new Point(to.X - bend, to.Y), to, true));
        return new PathGeometry([figure]);
    }

    /// <summary>The element whose descendants carry the anchors.</summary>
    public FrameworkElement? Root { get; set; }

    public ListBox? Queue { get; set; }

    public Brush? Ink => (Brush?)GetValue(InkProperty);
    public Brush? Accent => (Brush?)GetValue(AccentProperty);
    public Brush? AccentHalo => (Brush?)GetValue(AccentHaloProperty);
    public Brush? Link => (Brush?)GetValue(LinkProperty);
    public Brush? LinkHalo => (Brush?)GetValue(LinkHaloProperty);
    public Brush? Muted => (Brush?)GetValue(MutedProperty);
    public Brush? Surface => (Brush?)GetValue(SurfaceProperty);
    public Brush? OnAccent => (Brush?)GetValue(OnAccentProperty);
    public Brush? OnLink => (Brush?)GetValue(OnLinkProperty);

    public static void SetAnchor(DependencyObject element, string value) => element.SetValue(AnchorProperty, value);

    public static string GetAnchor(DependencyObject element) => (string)element.GetValue(AnchorProperty);

    private static DependencyProperty Brushed(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(WireLayer), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private void Measure()
    {
        var lines = Root is { IsVisible: true } && IsVisible ? Collect().ToArray() : [];
        var selected = Queue?.SelectedItem;
        if (selected != _shownFor && lines.Length > 0)
        {
            _shownFor = selected;
            var duration = SystemParameters.ClientAreaAnimation ? TimeSpan.FromMilliseconds(700) : TimeSpan.Zero;
            BeginAnimation(RevealProperty, new DoubleAnimation(0, 1, duration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            });
        }

        if (!lines.SequenceEqual(_lines))
        {
            _lines = lines;
            InvalidateVisual();
        }
    }

    private IEnumerable<Line> Collect()
    {
        var anchors = new List<FrameworkElement>();
        Find(Root!, anchors);
        if (anchors.FirstOrDefault(a => GetAnchor(a) == "Card") is not { } card
            || anchors.FirstOrDefault(a => GetAnchor(a) == "Preview") is not { } preview)
        {
            yield break;
        }

        var cardBounds = Bounds(card);
        var previewBounds = Bounds(preview);
        var y = Math.Round(previewBounds.Top + previewBounds.Height / 2);
        var left = new Point(cardBounds.Left, y);
        var right = new Point(cardBounds.Right, y);

        if (Queue?.ItemContainerGenerator.ContainerFromItem(Queue.SelectedItem) is FrameworkElement row && row.IsVisible)
        {
            var bounds = Bounds(row);
            var list = Bounds(Queue);
            var middle = bounds.Top + bounds.Height / 2;
            if (middle > list.Top && middle < list.Bottom)
            {
                yield return new Line(Stroke.Feed, new Point(Math.Round(bounds.Right), Math.Round(middle)), left, "");
            }
        }

        foreach (var node in anchors.Where(a => GetAnchor(a) is "Node" or "Nowhere"))
        {
            var bounds = Bounds(node);
            var end = new Point(Math.Round(bounds.Left + bounds.Width / 2), Math.Round(bounds.Top + bounds.Height / 2));
            if (GetAnchor(node) == "Nowhere")
            {
                yield return new Line(Stroke.Maybe, right, end, "");
                continue;
            }

            if (node.DataContext is not StationViewModel station)
            {
                continue;
            }

            switch (station.Role)
            {
                case StationRole.Move:
                    yield return new Line(Stroke.Move, right, end, Loc.Instance["Move"]);
                    break;
                case StationRole.Link or StationRole.Linked:
                    yield return new Line(Stroke.Link, right, end, Loc.Instance[station.Role == StationRole.Link ? "Link" : "Linked"]);
                    break;
                case StationRole.Maybe:
                    yield return new Line(Stroke.Maybe, right, end, "?");
                    break;
            }
        }
    }

    private Rect Bounds(FrameworkElement element) =>
        element.TransformToVisual(this).TransformBounds(new Rect(element.RenderSize));

    private static void Find(DependencyObject parent, List<FrameworkElement> found)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is FrameworkElement { IsVisible: true } element)
            {
                if (GetAnchor(element).Length > 0)
                {
                    found.Add(element);
                }

                Find(element, found);
            }
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var reveal = (double)GetValue(RevealProperty);
        if (_carried is { } carried)
        {
            Tether(dc, carried);
            return;
        }

        if (_lines.Length == 0 || SystemParameters.HighContrast)
        {
            return;
        }

        dc.PushClip(new RectangleGeometry(new Rect(-20, -20, (ActualWidth + 40) * reveal, ActualHeight + 40)));
        foreach (var line in _lines)
        {
            var path = Curve(line.From, line.To);
            var (brush, halo, width) = line.Style switch
            {
                Stroke.Move => (Accent, AccentHalo, 2.5),
                Stroke.Link => (Link, LinkHalo, 2.5),
                Stroke.Maybe => (Muted, null, 2.0),
                _ => (Ink, null, 2.0),
            };
            if (halo is not null)
            {
                dc.DrawGeometry(null, new Pen(halo, 11) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, path);
            }

            if ((_peek == "move" && line.Style == Stroke.Move) || (_peek == "link" && line.Style == Stroke.Link))
            {
                width = 5;
            }

            var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (line.Style == Stroke.Link)
            {
                // Dash lengths are in pen widths.
                pen.DashStyle = new DashStyle([3.2 / width, 2.4 / width], 0);
                pen.DashCap = PenLineCap.Flat;
            }
            else if (line.Style == Stroke.Maybe)
            {
                pen.DashStyle = new DashStyle([0.05, 2.5], 0);
                pen.DashCap = PenLineCap.Round;
            }

            dc.DrawGeometry(null, pen, path);
            dc.DrawEllipse(Surface, new Pen(brush, 2), line.From, 4.5, 4.5);
            if (line.Style == Stroke.Feed)
            {
                dc.DrawEllipse(Surface, new Pen(brush, 2), line.To, 4.5, 4.5);
            }

            // The bead shows which way the suggestion points; an unsure line has none.
            if (line.Style is Stroke.Move or Stroke.Link && reveal >= 1 && _alive && Motion.Enabled)
            {
                var run = new PointAnimationUsingPath
                {
                    PathGeometry = path,
                    Duration = TimeSpan.FromSeconds(2.2),
                    RepeatBehavior = RepeatBehavior.Forever,
                };
                dc.DrawEllipse(brush, null, line.From, run.CreateClock(), 4, null, 4, null);
            }
        }

        dc.Pop();

        foreach (var line in _lines.Where(l => l.Verb.Length > 0))
        {
            Verb(dc, line);
        }
    }

    private void Tether(DrawingContext dc, Carried carried)
    {
        if (SystemParameters.HighContrast)
        {
            return;
        }

        var brush = carried.Kind switch { DropKind.Move => Accent, DropKind.Link => Link, _ => Ink };
        var pen = new Pen(brush, 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        if (Anchored("Preview") is { } preview)
        {
            var dashed = new Pen(Muted, 1.5) { DashStyle = new DashStyle([4, 3], 0) };
            dc.DrawRoundedRectangle(null, dashed, Bounds(preview), 8, 8);
        }

        if (Queue?.ItemContainerGenerator.ContainerFromItem(Queue.SelectedItem) is FrameworkElement { IsVisible: true } row)
        {
            var bounds = Bounds(row);
            var end = new Point(carried.Cursor.X - (carried.Zone is null ? 30 : 140), carried.Cursor.Y + (carried.Zone is null ? 10 : -45));
            dc.DrawGeometry(null, pen, Curve(new Point(bounds.Right, bounds.Top + bounds.Height / 2), end));
        }

        if (carried.Zone?.DataContext is StationViewModel station && Anchored("Node", station.Id) is { } node)
        {
            var bounds = Bounds(node);
            var end = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
            var path = Curve(new Point(carried.Cursor.X - 85, carried.Cursor.Y - 45), end);
            dc.DrawGeometry(null, new Pen(carried.Kind == DropKind.Move ? AccentHalo : LinkHalo, 11), path);
            dc.DrawGeometry(null, pen, path);
            dc.DrawEllipse(brush, null, end, 6.5, 6.5);
        }
    }

    private void Verb(DrawingContext dc, Line line)
    {
        var (fill, text) = line.Style switch
        {
            Stroke.Move => (Accent, OnAccent),
            Stroke.Link => (Link, OnLink),
            _ => (Surface, Ink),
        };
        var label = new FormattedText(
            line.Verb, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            11, text, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var centre = new Point((line.From.X + line.To.X) / 2, (line.From.Y + line.To.Y) / 2);
        var width = Math.Min(Math.Max(label.Width + 16, 22), Math.Max(line.To.X - line.From.X - 4, 22));
        var pill = new Rect(centre.X - width / 2, centre.Y - 11, width, 22);
        dc.DrawRoundedRectangle(fill, line.Style == Stroke.Maybe ? new Pen(Muted, 1) : null, pill, 6, 6);
        dc.DrawText(label, new Point(centre.X - label.Width / 2, centre.Y - label.Height / 2));
    }
}
