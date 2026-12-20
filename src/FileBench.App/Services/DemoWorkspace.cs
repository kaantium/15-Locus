using System.IO;
using FileBench.Operations;

namespace FileBench.App.Services;

/// <summary>
/// A private copy of the fictional fixtures. The application keeps one, "session", and finds it again at
/// the next start, so what was decided and moved is still there. Nothing is ever overwritten.
/// </summary>
public sealed record DemoWorkspace(string Root)
{
    public string Inbox => Path.Combine(Root, "inbox");

    public string ProjectsFile => Path.Combine(Root, "projects.json");

    public static string DefaultParent => Path.Combine(Path.GetTempPath(), "FileBench-demo");

    /// <summary>
    /// The folder of earlier runs as it is, however incomplete; made from the fixtures when there is
    /// none. It appears under its name only once the copy is whole.
    /// </summary>
    public static DemoWorkspace OpenSession(string fixtures, string parent)
    {
        var root = Path.Combine(Path.GetFullPath(parent), "session");
        if (!Directory.Exists(root))
        {
            var half = root + ".new-" + Guid.NewGuid().ToString("N")[..6];
            WorkspaceCopier.CopyDirectory(fixtures, half);
            try
            {
                Directory.Move(half, root);
            }
            catch (IOException) when (Directory.Exists(root))
            {
                // Another instance was faster; its folder is as good.
            }
        }

        // A link here would put the "sample folder" wherever it leads.
        return new DirectoryInfo(root).LinkTarget is null
            ? new DemoWorkspace(root)
            : throw new IOException("The sample folder is a link: " + root);
    }

    public static DemoWorkspace Create(string fixtures, string parent)
    {
        var name = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6];
        var root = Path.Combine(Path.GetFullPath(parent), name);
        WorkspaceCopier.CopyDirectory(fixtures, root);
        return new DemoWorkspace(root);
    }
}
