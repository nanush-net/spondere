using System.Collections.Concurrent;
using Spondere.Core.Events;

namespace Spondere.Server.Stores;

// Per-tenant, per-stream FileEventStore registry. One store per (tenant, stream),
// created on first append and cached. Tenant root: {root}/{tenantId}/
internal sealed class EventStoreRegistry
{
    private readonly string _root;
    private readonly EventSequencer _sequencer;
    private readonly ConcurrentDictionary<(string tenant, string stream), FileEventStore> _stores = new();

    internal EventStoreRegistry(string root, EventSequencer sequencer)
    {
        _root = root;
        _sequencer = sequencer;
    }

    internal IEventStore GetOrAdd(string tenantId, string streamId)
    {
        return _stores.GetOrAdd((tenantId, streamId), key =>
        {
            string tenantRoot = Path.Combine(_root, key.tenant);
            Directory.CreateDirectory(tenantRoot);
            return new FileEventStore(key.stream, tenantRoot, _sequencer);
        });
    }
}