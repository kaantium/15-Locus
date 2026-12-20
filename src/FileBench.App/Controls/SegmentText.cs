using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using FileBench.App.Presentation;

namespace FileBench.App.Controls;

/// <summary>Writes segments into a TextBlock: emphasised names, differing path parts, numbered marks.</summary>
public static class SegmentText
{
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.RegisterAttached(
        "Segments", typeof(IReadOnlyList<Segment>), typeof(SegmentText), new PropertyMetadata(null, OnChanged));

    /// <summary>Resource key of the brush for emphasised names.</summary>
    public static readonly DependencyProperty AccentProperty = DependencyProperty.RegisterAttached(
        "Accent", typeof(string), typeof(SegmentText), new PropertyMetadata("Brush.Accent", OnChanged));

    public static readonly DependencyProperty LitMarkProperty = DependencyProperty.RegisterAttached(
        "LitMark", typeof(int), typeof(SegmentText), new PropertyMetadata(0, OnChanged));

    /// <summary>Puts the file name of a path on its own line.</summary>
    public static readonly DependencyProperty BreakLeafProperty = DependencyProperty.RegisterAttached(
        "BreakLeaf", typeof(bool), typeof(SegmentText), new PropertyMetadata(false, OnChanged));

    public static void SetBreakLeaf(TextBlock element, bool value) => element.SetValue(BreakLeafProperty, value);

    public static bool GetBreakLeaf(TextBlock element) => (bool)element.GetValue(BreakLeafProperty);

    public static void SetSegments(TextBlock element, IReadOnlyList<Segment>? value) => element.SetValue(SegmentsProperty, value);

    public static IReadOnlyList<Segment>? GetSegments(TextBlock element) => (IReadOnlyList<Segment>?)element.GetValue(SegmentsProperty);

    public static void SetAccent(TextBlock element, string value) => element.SetValue(AccentProperty, value);

    public static string GetAccent(TextBlock element) => (string)element.GetValue(AccentProperty);

    public static void SetLitMark(TextBlock element, int value) => element.SetValue(LitMarkProperty, value);

    public static int GetLitMark(TextBlock element) => (int)element.GetValue(LitMarkProperty);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block)
        {
            return;
        }

        block.Inlines.Clear();
        foreach (var segment in GetSegments(block) ?? [])
        {
            if (segment.Kind == SegmentKind.Leaf && GetBreakLeaf(block) && block.Inlines.Count > 0)
            {
                block.Inlines.Add(new LineBreak());
            }

            var run = new Run(segment.Kind is SegmentKind.Plain or SegmentKind.Leaf ? ShortText.Soft(segment.Text) : segment.Text);
            switch (segment.Kind)
            {
                case SegmentKind.Emphasis:
                    // A soft marker stroke behind the name, in the colour of the decision.
                    run.SetResourceReference(TextElement.ForegroundProperty, GetAccent(block));
                    if (GetAccent(block) is "Brush.Accent" or "Brush.Link")
                    {
                        run.SetResourceReference(TextElement.BackgroundProperty, GetAccent(block) + "Soft");
                    }

                    break;
                case SegmentKind.Diff:
                    run.FontWeight = FontWeights.Bold;
                    run.SetResourceReference(TextElement.BackgroundProperty, "Brush.Sun");
                    run.SetResourceReference(TextElement.ForegroundProperty, "Brush.OnSun");
                    break;
                case SegmentKind.Leaf:
                    run.FontWeight = FontWeights.Bold;
                    break;
                case SegmentKind.Mark:
                    block.Inlines.Add(Mark(segment, segment.Number == GetLitMark(block)));
                    continue;
            }

            block.Inlines.Add(run);
        }
    }

    private static InlineUIContainer Mark(Segment segment, bool lit)
    {
        var text = new TextBlock { Text = segment.Text };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Brush.OnSun");
        var number = new TextBlock
        {
            Text = segment.Number.ToString(System.Globalization.CultureInfo.CurrentCulture),
            FontSize = 9,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(4, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        number.SetResourceReference(TextBlock.ForegroundProperty, "Brush.OnSun");
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(text);
        row.Children.Add(number);
        var chip = new Border
        {
            Child = row,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(3, 0, 3, 0),
            BorderThickness = new Thickness(2),
        };
        chip.SetResourceReference(Border.BackgroundProperty, "Brush.Sun");
        chip.SetResourceReference(Border.BorderBrushProperty, lit ? "Brush.Highlight" : "Brush.Sun");
        return new InlineUIContainer(chip) { BaselineAlignment = BaselineAlignment.Center };
    }
}
