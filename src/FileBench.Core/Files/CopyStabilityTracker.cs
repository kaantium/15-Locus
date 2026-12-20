namespace FileBench.Core.Files;

/// <summary>
/// Decides whether a file has stopped changing: size and write time must stay equal for the quiet period.
/// This alone is not enough; the probe also has to open the file without write sharing. Not thread safe.
/// </summary>
public sealed class CopyStabilityTracker(TimeSpan quietPeriod, TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly Dictionary<string, State> _states = new(StringComparer.OrdinalIgnoreCase);

    public bool Observe(string path, long size, DateTime lastWriteUtc)
    {
        if (!_states.TryGetValue(path, out var state) || state.Size != size || state.LastWriteUtc != lastWriteUtc)
        {
            _states[path] = new State(size, lastWriteUtc, _time.GetTimestamp());
            return false;
        }

        return _time.GetElapsedTime(state.Since) >= quietPeriod;
    }

    /// <summary>Forgets files that are no longer present.</summary>
    public void Retain(IReadOnlySet<string> presentPaths)
    {
        foreach (var path in _states.Keys.Where(p => !presentPaths.Contains(p)).ToList())
        {
            _states.Remove(path);
        }
    }

    private readonly record struct State(long Size, DateTime LastWriteUtc, long Since);
}
