using System.Text.Json;
using FileBench.Core.Collections;

namespace FileBench.Core.Projects;

/// <param name="Collection">The project's collection.</param>
/// <param name="Markers">Labels that belong to this project only.</param>
/// <param name="Tools">Tool names; several projects may share one.</param>
/// <param name="TargetFolder">Full path suggested for moves.</param>
public sealed record ProjectProfile(
    Collection Collection,
    IReadOnlyList<string> Markers,
    IReadOnlyList<string> Tools,
    string TargetFolder);

/// <summary>Reads project definitions from JSON. Relative target folders resolve against the file's folder.</summary>
public static class ProjectProfileFile
{
    public static IReadOnlyList<ProjectProfile> Load(string jsonPath)
    {
        var fullPath = Path.GetFullPath(jsonPath);
        var baseFolder = Path.GetDirectoryName(fullPath)!;
        var entries = JsonSerializer.Deserialize<List<Entry>>(
            File.ReadAllText(fullPath), JsonSerializerOptions.Web) ?? [];

        return entries.Select(e =>
        {
            if (e?.Name is null || e.TargetFolder is null)
            {
                throw new JsonException("A project needs a name and a target folder.");
            }

            return new ProjectProfile(
                new Collection(e.Id, e.Name),
                Terms(e.Markers),
                Terms(e.Tools),
                Path.GetFullPath(e.TargetFolder, baseFolder));
        }).ToList();
    }

    private static string[] Terms(string?[]? terms) => terms?.OfType<string>().ToArray() ?? [];

    private sealed record Entry(Guid Id, string? Name, string?[]? Markers, string?[]? Tools, string? TargetFolder);
}
