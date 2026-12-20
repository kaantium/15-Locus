using FileBench.Core.Files;
using FileBench.Core.Projects;

namespace FileBench.Core.Suggestions;

public enum SuggestionLevel
{
    Strong,
    Uncertain,
    NoMatch,
}

public enum SuggestedAction
{
    Move,
    Link,
    Hold,
}

public enum ReasonCode
{
    /// <summary>Arguments: term, project name.</summary>
    ProjectMarkerInName,

    /// <summary>Arguments: tool name, project name.</summary>
    ToolNameInName,

    /// <summary>Arguments: project names.</summary>
    MatchesSeveralProjects,

    /// <summary>No arguments.</summary>
    ToolNameOnly,

    /// <summary>No arguments.</summary>
    NothingMatched,
}

public sealed record SuggestionReason(ReasonCode Code, IReadOnlyList<string> Arguments);

/// <param name="Level">Confidence level; no percentages.</param>
/// <param name="Action">Proposed next step. Never carried out without the user.</param>
/// <param name="CollectionIds">Candidate projects.</param>
/// <param name="TargetFolder">Set only for a strong move suggestion.</param>
/// <param name="Reasons">Why, as codes and arguments.</param>
public sealed record Suggestion(
    SuggestionLevel Level,
    SuggestedAction Action,
    IReadOnlyList<Guid> CollectionIds,
    string? TargetFolder,
    IReadOnlyList<SuggestionReason> Reasons);

public interface ISuggestionEngine
{
    Suggestion Suggest(FileRecord file, IReadOnlyList<ProjectProfile> projects);
}

/// <summary>Slice 1 test rule: looks at the file name only; the extension never picks a project.</summary>
public sealed class NameRuleSuggestionEngine : ISuggestionEngine
{
    public Suggestion Suggest(FileRecord file, IReadOnlyList<ProjectProfile> projects)
    {
        var tokens = NameTokens.Split(Path.GetFileNameWithoutExtension(file.Name));
        var hits = projects
            .Select(p => (
                Project: p,
                Marker: p.Markers.FirstOrDefault(m => NameTokens.Contains(tokens, m)),
                Tool: p.Tools.FirstOrDefault(t => NameTokens.Contains(tokens, t))))
            .Where(h => h.Marker is not null || h.Tool is not null)
            .ToList();

        var marked = hits.Where(h => h.Marker is not null).ToList();
        var candidates = marked.Count > 0 ? marked : hits;
        var reasons = new List<SuggestionReason>();
        foreach (var hit in candidates)
        {
            var name = hit.Project.Collection.Name;
            if (hit.Marker is not null)
            {
                reasons.Add(new SuggestionReason(ReasonCode.ProjectMarkerInName, [hit.Marker, name]));
            }

            if (hit.Tool is not null)
            {
                reasons.Add(new SuggestionReason(ReasonCode.ToolNameInName, [hit.Tool, name]));
            }
        }

        var ids = candidates.Select(h => h.Project.Collection.Id).ToList();

        if (marked.Count > 1)
        {
            reasons.Add(new SuggestionReason(
                ReasonCode.MatchesSeveralProjects, marked.Select(h => h.Project.Collection.Name).ToList()));
            return new Suggestion(SuggestionLevel.Uncertain, SuggestedAction.Link, ids, null, reasons);
        }

        if (marked is [{ Tool: not null } only])
        {
            return new Suggestion(
                SuggestionLevel.Strong, SuggestedAction.Move, ids, only.Project.TargetFolder, reasons);
        }

        if (marked.Count == 1)
        {
            return new Suggestion(SuggestionLevel.Uncertain, SuggestedAction.Hold, ids, null, reasons);
        }

        if (hits.Count > 0)
        {
            reasons.Add(new SuggestionReason(ReasonCode.ToolNameOnly, []));
            return new Suggestion(SuggestionLevel.Uncertain, SuggestedAction.Hold, ids, null, reasons);
        }

        return new Suggestion(
            SuggestionLevel.NoMatch, SuggestedAction.Hold, [], null,
            [new SuggestionReason(ReasonCode.NothingMatched, [])]);
    }
}
