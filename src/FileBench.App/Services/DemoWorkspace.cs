using System.IO;
using FileBench.Operations;

namespace FileBench.App.Services;

/// <summary>
/// A private copy of the fictional fixtures under %TEMP%\FileBench-demo. It is the only folder slice 1
/// watches. Each run gets a new folder and no file is ever overwritten.
/// </summary>
public sealed record DemoWorkspace(string Root)
{
    public string Inbox => Path.Combine(Root, "inbox");

    public string ProjectsFile => Path.Combine(Root, "projects.json");

    public static string DefaultParent => Path.Combine(Path.GetTempPath(), "FileBench-demo");

    public static DemoWorkspace Create(string fixtures, string parent)
    {
        var name = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6];
        var root = Path.Combine(Path.GetFullPath(parent), name);
        WorkspaceCopier.CopyDirectory(fixtures, root);
        return new DemoWorkspace(root);
    }
}
