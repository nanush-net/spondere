using System.Collections.Concurrent;
using Spondere.Core.Events;

namespace Spondere.Server.Stores;

// One FileEventStore per stream, created on first append and cached. The
// registry holds live stores so subsequent appends to the same stream reuse
// the same StreamCreated state and file path.
internal sealed class EventStoreRegistry
{
    private readonly string _root;
    private readonly EventSequencer _sequencer;
    private readonly ConcurrentDictionary<string, FileEventStore> _stores = new();

    internal EventStoreRegistry(string root, EventSequencer sequencer)
    {
        _root = root;
        _sequencer = sequencer;
    }

    internal IEventStore GetOrAdd(string streamId)
    {
        return _stores.GetOrAdd(streamId, id => new FileEventStore(id, _root, _sequencer));
    }
}