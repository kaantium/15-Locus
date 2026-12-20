using System.IO;
using FileBench.Core.Files;
using FileBench.Core.Planning;

namespace FileBench.App.Services;

/// <summary>
/// The development rule: a file is moved only when it starts and ends inside one folder, the sample
/// folder of this session. Both the path as written and where it really leads have to be inside.
/// </summary>
public sealed class MoveScope(string root, IFileProbe probe)
{
    public string Root { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    /// <summary>Reads the disk; call on a background thread.</summary>
    public bool Contains(MovePlan plan) => Holds(plan.SourcePath) && Holds(plan.TargetPath);

    private bool Holds(string file)
    {
        if (!Path.IsPathFullyQualified(file) || Path.GetDirectoryName(Path.GetFullPath(file)) is not { } folder)
        {
            return false;
        }

        // A junction inside the sample folder may lead anywhere.
        return Inside(folder, Root) && Inside(Real(folder), Real(Root));
    }

    private string Real(string folder)
    {
        var path = probe.ProbeDirectory(folder).FinalPath ?? folder;
        return path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
    }

    private static bool Inside(string path, string folder)
    {
        var parent = Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar;
        return (Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar)
            .StartsWith(parent, StringComparison.OrdinalIgnoreCase);
    }
}
