namespace FileBench.Operations;

/// <summary>
/// Copies a folder into a new one. Nothing is overwritten or deleted, and junctions and symbolic links
/// are neither followed nor recreated. A copy that fails half way is left as it is.
/// </summary>
public static class WorkspaceCopier
{
    public static void CopyDirectory(string sourceDirectory, string targetDirectory)
    {
        var source = new DirectoryInfo(Path.GetFullPath(sourceDirectory));
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetDirectory));

        if (!source.Exists)
        {
            throw new DirectoryNotFoundException(source.FullName);
        }

        if (source.LinkTarget is not null)
        {
            throw new IOException("The source folder is a link: " + source.FullName);
        }

        if (Path.Exists(target))
        {
            throw new IOException("The target already exists: " + target);
        }

        // Compare where the paths really lead, so a junction cannot hide that the target is inside.
        if (IsSameOrInside(Resolve(target), Resolve(source.FullName)))
        {
            throw new IOException("The target is inside the source: " + target);
        }

        Copy(source, target);
    }

    private static void Copy(DirectoryInfo source, string target)
    {
        Directory.CreateDirectory(target);
        var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };
        foreach (var entry in source.EnumerateFileSystemInfos("*", options))
        {
            if (entry.LinkTarget is not null)
            {
                continue;
            }

            var to = Path.Combine(target, entry.Name);
            if (entry is DirectoryInfo directory)
            {
                Copy(directory, to);
            }
            else
            {
                File.Copy(entry.FullName, to, overwrite: false);
            }
        }
    }

    private static string Resolve(string path)
    {
        var parent = Path.GetDirectoryName(path);
        if (parent is null)
        {
            return path;
        }

        var current = new DirectoryInfo(Path.Combine(Resolve(parent), Path.GetFileName(path)));
        return current.Exists && current.LinkTarget is not null
            && current.ResolveLinkTarget(returnFinalTarget: true) is { } real
                ? Resolve(real.FullName)
                : current.FullName;
    }

    private static bool IsSameOrInside(string path, string folder)
    {
        var prefix = Path.TrimEndingDirectorySeparator(folder);
        return path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(
                Path.EndsInDirectorySeparator(prefix) ? prefix : prefix + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);
    }
}
