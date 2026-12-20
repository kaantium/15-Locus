namespace FileBench.App.Presentation;

public static class PathDiff
{
    /// <summary>Splits a path into the folders shared with <paramref name="other"/>, the differing folders and the name.</summary>
    public static IReadOnlyList<Segment> Split(string path, string other)
    {
        var parts = path.Split('\\');
        var others = other.Split('\\');
        var shared = 0;
        while (shared < parts.Length - 1 && shared < others.Length - 1
            && string.Equals(parts[shared], others[shared], StringComparison.OrdinalIgnoreCase))
        {
            shared++;
        }

        var segments = new List<Segment>();
        if (shared > 0)
        {
            segments.Add(new Segment(string.Join('\\', parts[..shared]) + "\\"));
        }

        if (shared < parts.Length - 1)
        {
            segments.Add(new Segment(string.Join('\\', parts[shared..^1]) + "\\", SegmentKind.Diff));
        }

        segments.Add(new Segment(parts[^1], SegmentKind.Leaf));
        return segments;
    }
}
