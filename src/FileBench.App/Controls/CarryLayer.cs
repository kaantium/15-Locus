using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using FileBench.App.Localization;
using FileBench.App.ViewModels;

namespace FileBench.App.Controls;

/// <summary>
/// The moving parts above the window: the file held by the pointer, the sentence that says what letting go
/// would do, and the chip that flows to a collection after a decision. What happens is decided by the
/// view model; this only shows it.
/// </summary>
public sealed class CarryLayer : Canvas
{
    private const double Threshold = 8;

    private Window? _window;
    private MainViewModel? _viewModel;
    private WireLayer? _wires;
    private FrameworkElement? _stage;

    private FileItemViewModel? _pressed;
    private Point _start;
    private double _lastX;
    private double _tilt;
    private bool _carrying;
    private bool _settling;
    private bool _dropping;

    private FrameworkElement? _card;
    private Border? _face;
    private Border? _result;
    private TextBlock? _sentence;
    private FrameworkElement? _zone;

    public bool IsCarrying => _carrying;

    public void Attach(Window window, MainViewModel viewModel, WireLayer wires, FrameworkElement stage)
    {
        (_window, _viewModel, _wires, _stage) = (window, viewModel, wires, stage);
        viewModel.Flow = Flow;
        window.PreviewMouseLeftButtonDown += OnDown;
        window.PreviewMouseMove += OnMove;
        window.PreviewMouseLeftButtonUp += OnUp;
        window.LostMouseCapture += (_, e) =>
        {
            if (e.OriginalSource == window && !_settling)
            {
                Cancel();
            }
        };
        window.Deactivated += (_, _) => Cancel();
    }

    /// <summary>Esc, focus loss or letting go elsewhere: the card goes back and nothing changes.</summary>
    public void Cancel()
    {
        _pressed = null;
        if (!_carrying)
        {
            return;
        }

        Finish();
        _viewModel!.CancelDrag();
        _wires!.Release();
        Remove(ref _result);

        var card = _card;
        _card = null;
        if (card is null || !Motion.Enabled || _wires.Anchored("Preview") is not { } preview)
        {
            Children.Remove(card);
            return;
        }

        var home = Centre(preview);
        var place = Place(card);
        var back = new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut };
        Scale(_face!, 1, default);
        var x = Motion.To(place.X, home.X - 66, 280, back);
        x.Completed += (_, _) => Children.Remove(card);
        place.BeginAnimation(TranslateTransform.XProperty, x);
        place.BeginAnimation(TranslateTransform.YProperty, Motion.To(place.Y, home.Y - 60, 280, back));
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = null;
        if (_carrying || _viewModel!.IsConfirmOpen)
        {
            return;
        }

        for (var at = e.OriginalSource as DependencyObject; at is not null && _pressed is null; at = Above(at))
        {
            if (at is ListBoxItem { DataContext: FileItemViewModel item })
            {
                _pressed = item;
            }
            else if (at is FrameworkElement element && WireLayer.GetAnchor(element) == "Preview")
            {
                _pressed = _viewModel.Selected;
            }
        }

        _start = e.GetPosition(this);
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        var at = e.GetPosition(this);
        if (!_carrying)
        {
            if (_pressed is null || e.LeftButton != MouseButtonState.Pressed
                || Math.Abs(at.X - _start.X) + Math.Abs(at.Y - _start.Y) < Threshold || !Begin(_pressed))
            {
                return;
            }
        }

        e.Handled = true;
        if (_settling || _card is null)
        {
            return;
        }

        _tilt = Motion.Enabled ? Math.Clamp(_tilt * 0.7 + (at.X - _lastX) * 0.35, -7, 7) : 0;
        _lastX = at.X;
        ((RotateTransform)((TransformGroup)_card.RenderTransform).Children[0]).Angle = _tilt;
        var place = Place(_card);
        (place.X, place.Y) = (at.X - 44, at.Y - 30);

        var zone = ZoneAt(e.GetPosition(_window));
        if (zone != _zone)
        {
            Hover(zone);
        }

        // Snapped, the card waits to the left of the choice so that it covers none of them. At half size it is
        // 110 wide and drawn 22 in and 59 down to its middle.
        var tether = e.GetPosition(_wires);
        if (_zone is { IsVisible: true })
        {
            var corner = _zone.TransformToVisual(this).Transform(default);
            (place.X, place.Y) = (corner.X - 146, corner.Y + (_zone.ActualHeight / 2) - 59);
            tether = TranslatePoint(new Point(place.X + 77, place.Y + 59), _wires);
        }

        _wires!.Hold(tether, _zone, _viewModel!.DragKind);
    }

    private bool Begin(FileItemViewModel item)
    {
        _pressed = null;
        if (!_viewModel!.BeginDrag(item))
        {
            return false;
        }

        _carrying = true;
        _zone = null;
        _lastX = _start.X;
        _tilt = 0;
        _card = Card(item);
        _result = Result();
        Children.Add(_card);
        Children.Add(_result);
        Say();
        _stage!.Opacity = 0.22;
        _window!.Cursor = Cursors.SizeAll;
        _window.CaptureMouse();
        return true;
    }

    private void Hover(FrameworkElement? zone)
    {
        if (_zone is not null)
        {
            Zoom(_zone, 1);
        }

        var kind = zone?.Tag is DropKind tag ? tag : DropKind.None;
        _viewModel!.HoverDrop(zone?.DataContext as StationViewModel, kind);
        _zone = _viewModel.DragKind == DropKind.None ? null : zone;
        if (_zone is not null)
        {
            Zoom(_zone, 1.04);
        }

        Scale(_face!, _zone is null ? 1 : 0.5, default);
        Say();
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        _pressed = null;
        if (!_carrying || _settling)
        {
            return;
        }

        e.Handled = true;
        if (_zone?.DataContext is not StationViewModel station || _wires!.Anchored("Node", station.Id) is not { } node)
        {
            Cancel();
            return;
        }

        if (!Motion.Enabled)
        {
            Complete();
            return;
        }

        // Drawn to the collection's node, then applied.
        _settling = true;
        Remove(ref _result);
        var end = Centre(node);
        var place = Place(_card!);
        Scale(_face!, 0.1, default);
        _card!.BeginAnimation(OpacityProperty, Motion.To(1, 0, 240));
        place.BeginAnimation(TranslateTransform.XProperty, Motion.To(place.X, end.X - 44, 240));
        var card = _card;
        var y = Motion.To(place.Y, end.Y - 30, 240);
        y.Completed += (_, _) =>
        {
            if (_card == card)
            {
                Complete();
            }
        };
        place.BeginAnimation(TranslateTransform.YProperty, y);
    }

    private void Complete()
    {
        if (!_carrying)
        {
            return;
        }

        var node = _zone?.DataContext is StationViewModel station ? _wires!.Anchored("Node", station.Id) : null;
        var link = _viewModel!.DragKind == DropKind.Link;
        Finish();
        Remove(ref _result);
        Children.Remove(_card);
        _card = null;
        _wires!.Release();

        // The card has already travelled there, so the decision does not flow a second time.
        _dropping = true;
        _viewModel.Drop();
        _dropping = false;
        if (link && node is not null)
        {
            Motion.Pulse(node, 1.9, 600);
        }
    }

    private void Finish()
    {
        _carrying = _settling = false;
        _zone = null;
        _stage!.Opacity = 1;
        _window!.Cursor = null;
        if (_window.IsMouseCaptured)
        {
            _window.ReleaseMouseCapture();
        }
    }

    /// <summary>The decided file flows along its line; without a destination it drops out of the card.</summary>
    private async Task Flow(FlowRequest request)
    {
        if (_dropping || !Motion.Enabled || !_window!.IsVisible
            || _wires!.Anchored("Preview") is not { } preview)
        {
            return;
        }

        var middle = Centre(preview);
        var edge = preview.TransformToVisual(this).Transform(new Point(preview.ActualWidth, 0)).X;
        var nodes = request.CollectionIds.Select(id => _wires.Anchored("Node", id)).OfType<FrameworkElement>().ToList();
        List<PathGeometry> routes = nodes.Count > 0
            ? nodes.Select(node => WireLayer.Curve(new Point(edge, middle.Y), Centre(node))).ToList()
            : [new PathGeometry([new PathFigure(middle, [new LineSegment(new Point(middle.X, middle.Y + 160), true)], false)])];
        var chips = new List<FrameworkElement>();
        foreach (var route in routes)
        {
            var size = new ScaleTransform();
            var chip = Chip(request.Extension, size);
            var path = new MatrixTransform(new Matrix(1, 0, 0, 1, route.Figures[0].StartPoint.X, route.Figures[0].StartPoint.Y));
            chip.RenderTransform = path;
            chips.Add(chip);
            Children.Add(chip);
            size.BeginAnimation(ScaleTransform.ScaleXProperty, Motion.To(1.25, 0.55, 560));
            size.BeginAnimation(ScaleTransform.ScaleYProperty, Motion.To(1.25, 0.55, 560));
            path.BeginAnimation(MatrixTransform.MatrixProperty, new MatrixAnimationUsingPath
            {
                PathGeometry = route,
                Duration = TimeSpan.FromMilliseconds(560),
                AccelerationRatio = 0.45,
                DecelerationRatio = 0.45,
            });
            if (nodes.Count == 0)
            {
                chip.BeginAnimation(OpacityProperty, Motion.To(1, 0, 560));
            }
        }

        _stage!.Opacity = 0.25;
        await Task.Delay(560);
        _stage.Opacity = 1;
        chips.ForEach(Children.Remove);
        nodes.ForEach(node => Motion.Pulse(node, 1.9, 600));
    }

    private FrameworkElement Card(FileItemViewModel item)
    {
        var frame = new Border { Height = 136, CornerRadius = new CornerRadius(6) };
        if (item.Preview is { HasPicture: true, Image: { } image })
        {
            frame.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        }
        else
        {
            var icon = new Icon
            {
                Data = (Geometry)FindResource("Icon.File"), Size = 36,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            icon.SetResourceReference(Icon.ForegroundProperty, "Brush.Mute");
            frame.SetResourceReference(Border.BackgroundProperty, "Brush.Sunken");
            frame.Child = icon;
        }

        var name = new TextBlock
        {
            Text = item.Name, FontSize = 12, FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 7, 8, 3),
        };
        _face = new Border
        {
            Width = 220, Padding = new Thickness(6), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            Child = new StackPanel { Children = { frame, name } },
            RenderTransform = new TransformGroup { Children = { new ScaleTransform(1, 1, 44, 30), new TranslateTransform() } },
        };
        _face.SetResourceReference(Border.BackgroundProperty, "Brush.Surface");
        _face.SetResourceReference(EffectProperty, "Shadow.Float");
        return new Grid
        {
            Children = { _face },
            RenderTransform = new TransformGroup { Children = { new RotateTransform(0, 44, 30), new TranslateTransform() } },
        };
    }

    private static Border Chip(string extension, ScaleTransform size)
    {
        var face = new Border
        {
            Width = 52, Height = 52, CornerRadius = new CornerRadius(6),
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = size,
            Child = new TextBlock
            {
                Text = extension, FontSize = 11, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        face.SetResourceReference(Border.BackgroundProperty, "Brush.Sun");
        face.SetResourceReference(TextElement.ForegroundProperty, "Brush.OnSun");
        return new Border { Width = 52, Height = 52, Margin = new Thickness(-26, -26, 0, 0), Child = face };
    }

    private Border Result()
    {
        _sentence = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(_sentence, AutomationLiveSetting.Polite);
        var hint = new TextBlock { Text = Loc.Instance["EscHint"], FontSize = 11, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Mute");
        var box = new Border
        {
            MaxWidth = 560, Padding = new Thickness(20, 10, 20, 10), CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(2), Child = new StackPanel { Children = { _sentence, hint } },
        };
        box.SetResourceReference(Border.BackgroundProperty, "Brush.Surface");
        box.SetResourceReference(EffectProperty, "Shadow.Float");
        box.SizeChanged += (_, _) => SetLeft(box, (ActualWidth - box.ActualWidth) / 2);
        SetTop(box, 10);
        return box;
    }

    private void Say()
    {
        if (_result is null || _sentence is null)
        {
            return;
        }

        var (result, face) = _viewModel!.DragKind switch
        {
            DropKind.Move => ("Brush.Accent", "Brush.Accent"),
            DropKind.Link => ("Brush.Link", "Brush.Link"),
            _ => ("Brush.Control", "Brush.Line"),
        };
        _result.SetResourceReference(Border.BorderBrushProperty, result);
        _face!.SetResourceReference(Border.BorderBrushProperty, face);
        _face.BorderThickness = new Thickness(_viewModel.DragKind == DropKind.None ? 1 : 4);
        _sentence.Text = _viewModel.DragSentence;
        UIElementAutomationPeer.CreatePeerForElement(_sentence)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private static TranslateTransform Place(FrameworkElement card) =>
        (TranslateTransform)((TransformGroup)card.RenderTransform).Children[1];

    private static void Scale(Border face, double scale, Vector shift)
    {
        var group = (TransformGroup)face.RenderTransform;
        var size = (ScaleTransform)group.Children[0];
        var place = (TranslateTransform)group.Children[1];
        Set(size, ScaleTransform.ScaleXProperty, scale);
        Set(size, ScaleTransform.ScaleYProperty, scale);
        Set(place, TranslateTransform.XProperty, shift.X);
        Set(place, TranslateTransform.YProperty, shift.Y);
    }

    private static void Zoom(FrameworkElement zone, double scale)
    {
        if (zone.RenderTransform is not ScaleTransform { IsFrozen: false } transform)
        {
            zone.RenderTransformOrigin = new Point(0.5, 0.5);
            zone.RenderTransform = transform = new ScaleTransform();
        }

        Set(transform, ScaleTransform.ScaleXProperty, scale);
        Set(transform, ScaleTransform.ScaleYProperty, scale);
    }

    private static void Set(Animatable target, DependencyProperty property, double value)
    {
        var from = (double)target.GetValue(property);
        target.BeginAnimation(property, null);
        target.SetValue(property, value);
        Motion.Play(target, property, from, value, 200);
    }

    private FrameworkElement? ZoneAt(Point point)
    {
        for (var at = _window!.InputHitTest(point) as DependencyObject; at is not null; at = Above(at))
        {
            if (at is FrameworkElement { Tag: DropKind } zone)
            {
                return zone;
            }
        }

        return null;
    }

    private void Remove(ref Border? element)
    {
        Children.Remove(element);
        element = null;
    }

    private Point Centre(FrameworkElement element) =>
        element.TransformToVisual(this).Transform(new Point(element.ActualWidth / 2, element.ActualHeight / 2));

    private static DependencyObject? Above(DependencyObject child) =>
        child is Visual ? VisualTreeHelper.GetParent(child) : LogicalTreeHelper.GetParent(child);
}
