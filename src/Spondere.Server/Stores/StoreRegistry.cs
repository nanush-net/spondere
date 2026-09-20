using System.Collections.Concurrent;
using Spondere.Core.Config;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

// Per-user, per-entity-type FileStore<T> registry. One store per
// (user, entity type), created on first access and cached.
// User root: {root}/{userId}/{entityType}/
//
// The registry holds stores for all entity types (Archetype, Instance,
// Promoted) keyed by (userId, Type). Each entity type has its own
// StoreSerializer<T> registered at composition.
internal sealed class StoreRegistry
{
    private readonly string _root;
    private readonly ConcurrentDictionary<(string user, Type entityType), object> _stores = new();

    internal StoreRegistry(string root)
    {
        _root = root;
    }

    internal IStore<Archetype> GetArchetypeStore(string userId)
    {
        return (IStore<Archetype>)_stores.GetOrAdd((userId, typeof(Archetype)), _ =>
            CreateStore<Archetype>(userId, "archetypes", new ArchetypeSerializer()));
    }

    internal IStore<Instance> GetInstanceStore(string userId)
    {
        return (IStore<Instance>)_stores.GetOrAdd((userId, typeof(Instance)), _ =>
            CreateStore<Instance>(userId, "instances", new InstanceSerializer()));
    }

    internal IStore<Promoted> GetPromotedStore(string userId)
    {
        return (IStore<Promoted>)_stores.GetOrAdd((userId, typeof(Promoted)), _ =>
            CreateStore<Promoted>(userId, "promoted", new PromotedSerializer()));
    }

    private FileStore<T> CreateStore<T>(string userId, string entityDirectoryName, StoreSerializer<T> serializer) where T : class
    {
        string entityRoot = Path.Combine(_root, userId, entityDirectoryName);
        Directory.CreateDirectory(entityRoot);
        return new FileStore<T>(entityRoot, serializer);
    }
}