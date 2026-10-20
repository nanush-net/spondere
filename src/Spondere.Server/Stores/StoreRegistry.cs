using System.Collections.Concurrent;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Holds one entity store per user and entity type.</summary>
/// <remarks>
/// A store is created on first access and cached. A user's entities live under the user's own directory, one
/// subdirectory per entity type. Each entity type supplies its own type info.
/// </remarks>
internal sealed class StoreRegistry
{
    private readonly string _root;
    private readonly ConcurrentDictionary<(string user, Type entityType), object> _stores = new();

    internal StoreRegistry(string root)
    {
        _root = root;
    }

    /// <summary>Gets the archetype store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archetype store. Never null.</returns>
    internal IEntityStore<Archetype> GetArchetypeStore(string userId)
    {
        return (IEntityStore<Archetype>)_stores.GetOrAdd((userId, typeof(Archetype)), _ =>
            CreateStore<Archetype>(userId, "archetypes", new ArchetypeTypeInfo()));
    }

    /// <summary>Gets the instance store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's instance store. Never null.</returns>
    internal IEntityStore<Instance> GetInstanceStore(string userId)
    {
        return (IEntityStore<Instance>)_stores.GetOrAdd((userId, typeof(Instance)), _ =>
            CreateStore<Instance>(userId, "instances", new InstanceTypeInfo()));
    }

    /// <summary>Gets the promotion store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's promotion store. Never null.</returns>
    internal IEntityStore<Promoted> GetPromotedStore(string userId)
    {
        return (IEntityStore<Promoted>)_stores.GetOrAdd((userId, typeof(Promoted)), _ =>
            CreateStore<Promoted>(userId, "promoted", new PromotedTypeInfo()));
    }

    /// <summary>Gets the event stream store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's event stream store. Never null.</returns>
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
