using FileBench.Core.Files;

namespace FileBench.App.ViewModels;

/// <summary>Exactly what one decision did, so that undoing it takes back that and nothing else.</summary>
/// <param name="Links">Collections this decision linked; links that existed before are not listed.</param>
/// <param name="Before">Disposition to restore; null when the decision only linked.</param>
/// <param name="After">Disposition the decision set.</param>
internal sealed record Decision(
    Guid FileId, string Name, DateTime Utc, IReadOnlyList<Guid> Links,
    FileDisposition? Before = null, FileDisposition? After = null);

/// <summary>A line of the history box.</summary>
public sealed record HistoryLine(string Time, string Verb, string Name, bool IsLatest);
