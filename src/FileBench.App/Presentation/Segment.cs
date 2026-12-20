namespace FileBench.App.Presentation;

public enum SegmentKind
{
    Plain,

    /// <summary>A collection or folder name inside a sentence.</summary>
    Emphasis,

    /// <summary>The part of a path that differs from the other one.</summary>
    Diff,

    /// <summary>The file name at the end of a path.</summary>
    Leaf,

    /// <summary>The part of a file name a reason points at; <see cref="Segment.Number"/> is the reason.</summary>
    Mark,
}

public sealed record Segment(string Text, SegmentKind Kind = SegmentKind.Plain, int Number = 0);
