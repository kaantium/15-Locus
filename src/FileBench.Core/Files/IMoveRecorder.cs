namespace FileBench.Core.Files;

/// <summary>Tells the catalog about a move made by the application.</summary>
public interface IMoveRecorder
{
    /// <summary>
    /// The record keeps its id, links and disposition. <paramref name="filed"/> is true for a move and
    /// false for an undo. An unknown file is ignored.
    /// </summary>
    void RecordMove(Guid fileId, string fromPath, FileSnapshot at, bool filed);
}
