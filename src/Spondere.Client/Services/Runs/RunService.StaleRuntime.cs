using System.Collections.Concurrent;
using Spondere.Core.Entities;

namespace Spondere.Client.Services.Runs;

/// <summary>Tracks the streams whose live runtime was built from an archetype that changed since.</summary>
/// <remarks>
/// A runtime is built once and kept until released, so an archetype save does not reach it: the graph and the
/// resolved config inside the runtime are the ones it was built with. This tracks that drift so the UI can offer
/// a restart instead of letting the stale runtime run silently against an old graph. Streams without a runtime
/// are never stale — the next fire builds from the saved archetype, so nothing is tracked.
/// A stream leaves the stale set when its runtime is released (nothing left to restart) or rebuilt (it was built
/// from the current archetype). The release path also runs on a failed build, so a stream never lingers as stale
/// with no runtime behind it.
/// </remarks>
public sealed partial class RunService
{
    private readonly ConcurrentDictionary<string, byte> _staleRuntimes = [];

    /// <summary>Raised when a stream's runtime staleness changes; true when it became stale, false when cleared.</summary>
    public event Action<string, bool>? RuntimeStaleChanged;

    /// <summary>Gets the ids of the streams whose runtime is stale.</summary>
    /// <remarks>Filtered to streams with a live runtime, so the answer never names a stream that has nothing to restart.</remarks>
    public IReadOnlyList<string> GetStaleStreamIds() =>
        _staleRuntimes.Keys.Where(_runtimes.ContainsKey).ToList();

    /// <summary>Marks every live runtime built from the updated archetype stale.</summary>
    /// <remarks>Runs synchronously on the entity-service thread, like every other event subscriber. The work is a scan of the runtime table, so it is cheap; marking never tears anything down.</remarks>
    private void OnArchetypeUpdated(Archetype archetype)
    {
        foreach (KeyValuePair<string, StreamRuntime> entry in _runtimes)
        {
            if (entry.Value.Archetype.Id != archetype.Id)
                continue;

            if (_staleRuntimes.TryAdd(entry.Key, 0))
                RuntimeStaleChanged?.Invoke(entry.Key, true);
        }
    }

    /// <summary>Drops the stream from the stale set, raising the event only when it was marked.</summary>
    private void ClearStaleRuntime(string streamId)
    {
        if (_staleRuntimes.TryRemove(streamId, out _))
            RuntimeStaleChanged?.Invoke(streamId, false);
    }
}
