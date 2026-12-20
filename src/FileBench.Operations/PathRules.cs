namespace FileBench.Operations;

internal static class PathRules
{
    /// <summary>Compares full paths as text; resolve links before calling where that matters.</summary>
    public static bool IsSameOrInside(string path, string folder)
    {
        var prefix = Path.TrimEndingDirectorySeparator(folder);
        return path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(
                Path.EndsInDirectorySeparator(prefix) ? prefix : prefix + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);
    }
}
