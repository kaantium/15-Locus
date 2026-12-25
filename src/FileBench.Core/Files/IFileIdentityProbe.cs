namespace FileBench.Core.Files;

/// <summary>
/// Asks the disk whether a file identity still exists on its volume. Implemented in the Windows project.
/// Fail closed: every doubt is null, never false.
/// </summary>
public interface IFileIdentityProbe
{
    /// <returns>
    /// true: the identity still exists somewhere on the volume; false: confirmed gone on every volume that
    /// could be asked; null: the check could not be made.
    /// </returns>
    bool? IsPresent(FileIdentity identity);
}
