namespace FileBench.App.ViewModels;

public enum DropKind
{
    None,

    /// <summary>Link to the collection; the file stays where it is.</summary>
    Link,

    /// <summary>Ask to move into the collection's suggested folder.</summary>
    Move,
}

/// <summary>A decision on its way, so the view can show the file flowing to where it goes.</summary>
/// <param name="Extension">Written on the travelling chip.</param>
/// <param name="CollectionIds">Where it goes; empty for hold and ignore.</param>
public sealed record FlowRequest(string Extension, IReadOnlyList<Guid> CollectionIds);
