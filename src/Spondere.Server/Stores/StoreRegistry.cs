using System.Collections.Concurrent;
using Spondere.Core.Config;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

// Per-user, per-entity-type FileEntityStore<T> registry. One store per
// (user, entity type), created on first access and cached.
// User root: {root}/{userId}/{entityType}/
//
// The registry holds stores for all entity types (Archetype, Instance,
// Promoted, EventStream) keyed by (userId, Type). Each entity type has its
// own EntityTypeInfo<T> registered at composition.
internal sealed class StoreRegistry
{
    private readonly string _root;
    private readonly ConcurrentDictionary<(string user, Type entityType), object> _stores = new();

    internal StoreRegistry(string root)
    {
        _root = root;
    }

    internal IEntityStore<Archetype> GetArchetypeStore(string userId)
    {
        return (IEntityStore<Archetype>)_stores.GetOrAdd((userId, typeof(Archetype)), _ =>
            CreateStore<Archetype>(userId, "archetypes", new ArchetypeTypeInfo()));
    }

    internal IEntityStore<Instance> GetInstanceStore(string userId)
    {
        return (IEntityStore<Instance>)_stores.GetOrAdd((userId, typeof(Instance)), _ =>
            CreateStore<Instance>(userId, "instances", new InstanceTypeInfo()));
    }

    internal IEntityStore<Promoted> GetPromotedStore(string userId)
    {
        return (IEntityStore<Promoted>)_stores.GetOrAdd((userId, typeof(Promoted)), _ =>
            CreateStore<Promoted>(userId, "promoted", new PromotedTypeInfo()));
    }

    internal IEntityStore<EventStream> GetEventStreamStore(string userId)
    {
        return (IEntityStore<EventStream>)_stores.GetOrAdd((userId, typeof(EventStream)), _ =>
            CreateStore<EventStream>(userId, "streams", new EventStreamTypeInfo()));
    }

    private FileEntityStore<T> CreateStore<T>(string userId, string entityDirectoryName, EntityTypeInfo<T> typeInfo) where T : class
    {
        string entityRoot = Path.Combine(_root, userId, entityDirectoryName);
        Directory.CreateDirectory(entityRoot);
        return new FileEntityStore<T>(entityRoot, typeInfo);
    }
}
