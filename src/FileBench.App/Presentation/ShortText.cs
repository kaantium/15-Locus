namespace FileBench.App.Presentation;

/// <summary>Long names and paths, shortened for the main screen. The confirmation always shows them whole.</summary>
public static class ShortText
{
    private const char BreakPoint = '\u200B';

    /// <summary>Cuts the middle, so the start, the version suffix and the extension stay readable.</summary>
    public static string Middle(string name, int max)
    {
        if (name.Length <= max)
        {
            return name;
        }

        // Cut only between text elements, never inside a surrogate pair or an accented letter.
        var starts = System.Globalization.StringInfo.ParseCombiningCharacters(name);
        var head = starts.LastOrDefault(i => i <= (max + 1) / 2);
        var tail = starts.FirstOrDefault(i => i >= name.Length - (max / 2) + 1, name.Length);
        return name[..head] + "…" + name[tail..];
    }

    /// <summary>Lets a name wrap after "_" and "-" instead of in the middle of a word.</summary>
    public static string Soft(string name) =>
        name.Replace("_", "_" + BreakPoint).Replace("-", "-" + BreakPoint);

    /// <summary>
    /// The folders that tell places apart: everything below <paramref name="root"/>, otherwise the last two.
    /// </summary>
    public static IReadOnlyList<string> Crumbs(string folder, string? root)
    {
        if (!string.IsNullOrEmpty(root))
        {
            var prefix = root.TrimEnd('\\') + "\\";
            if (folder.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return folder[prefix.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
            }
        }

        var parts = folder.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 3 ? parts : ["…", parts[^2], parts[^1]];
    }

    /// <summary>Crumbs as text runs; with <paramref name="mark"/> the folders below the first are highlighted.</summary>
    public static IReadOnlyList<Segment> CrumbSegments(string folder, string? root, bool mark = false)
    {
        var segments = new List<Segment>();
        foreach (var part in Crumbs(folder, root))
        {
            if (segments.Count > 0)
            {
                segments.Add(new Segment("  ›  "));
            }

            segments.Add(new Segment(part, mark && segments.Count > 0 ? SegmentKind.Diff : SegmentKind.Plain));
        }

        return segments;
    }
}
