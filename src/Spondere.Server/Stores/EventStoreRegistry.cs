using System.Collections.Concurrent;
using Spondere.Core.Events;

namespace Spondere.Server.Stores;

// Per-user, per-stream FileEventStore registry. One store per (user, stream),
// created on first append and cached. User root: {root}/{userId}/
internal sealed class EventStoreRegistry
{
    private readonly string _root;
    private readonly EventSequencer _sequencer;
    private readonly ConcurrentDictionary<(string user, string stream), FileEventStore> _stores = new();

    internal EventStoreRegistry(string root, EventSequencer sequencer)
    {
        _root = root;
        _sequencer = sequencer;
    }

    internal IEventStore GetOrAdd(string userId, string streamId)
    {
        return _stores.GetOrAdd((userId, streamId), key =>
        {
            string userRoot = Path.Combine(_root, key.user);
            Directory.CreateDirectory(userRoot);
            return new FileEventStore(key.stream, userRoot, _sequencer);
        });
    }
}