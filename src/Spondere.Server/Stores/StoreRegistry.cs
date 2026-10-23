using System.Collections.Concurrent;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Holds one entity store per user and entity type.</summary>
/// <remarks>
/// A store is created on first access and cached. A user's entities live under the user's own directory, one
/// subdirectory per entity type. Each entity type supplies its own type info, and the directory each one lives
/// in comes from the server's data layout.
/// </remarks>
internal sealed class StoreRegistry
{
    private readonly ServerDataLayout _layout;
    private readonly ConcurrentDictionary<(string user, Type entityType), object> _stores = new();

    internal StoreRegistry(ServerDataLayout layout)
    {
        _layout = layout;
    }

    /// <summary>Gets the archetype store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archetype store. Never null.</returns>
    internal IEntityStore<Archetype> GetArchetypeStore(string userId)
    {
        return (IEntityStore<Archetype>)_stores.GetOrAdd((userId, typeof(Archetype)), _ =>
            CreateStore<Archetype>(_layout.ArchetypesRoot(userId), new ArchetypeTypeInfo()));
    }

    /// <summary>Gets the instance store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's instance store. Never null.</returns>
    internal IEntityStore<Instance> GetInstanceStore(string userId)
    {
        return (IEntityStore<Instance>)_stores.GetOrAdd((userId, typeof(Instance)), _ =>
            CreateStore<Instance>(_layout.InstancesRoot(userId), new InstanceTypeInfo()));
    }

    /// <summary>Gets the promotion store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's promotion store. Never null.</returns>
    internal IEntityStore<Promoted> GetPromotedStore(string userId)
    {
        return (IEntityStore<Promoted>)_stores.GetOrAdd((userId, typeof(Promoted)), _ =>
            CreateStore<Promoted>(_layout.PromotedRoot(userId), new PromotedTypeInfo()));
    }

    /// <summary>Gets the event stream store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's event stream store. Never null.</returns>
    internal IEntityStore<EventStream> GetEventStreamStore(string userId)
    {
        return (IEntityStore<EventStream>)_stores.GetOrAdd((userId, typeof(EventStream)), _ =>
            CreateStore<EventStream>(_layout.EventStreamEntitiesRoot(userId), new EventStreamTypeInfo()));
    }

    private static FileEntityStore<T> CreateStore<T>(string root, EntityTypeInfo<T> typeInfo) where T : class
    {
        Directory.CreateDirectory(root);
        return new FileEntityStore<T>(root, typeInfo);
    }
}
