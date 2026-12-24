using System.Collections.Concurrent;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;
using Microsoft.Extensions.Logging;

namespace Spondere.Server.Stores;

/// <summary>Holds one entity store per user and entity type.</summary>
/// <remarks>
/// A store is created on first access and cached. A user's entities live under the user's own directory, one
/// subdirectory per entity type, and each type's archive mirror sits at the matching path under the archive root.
/// Each entity type supplies its own type info, and the directories each one lives in come from the server's data
/// layout.
/// </remarks>
internal sealed class StoreRegistry
{
    // The shared stores are installation-scope, so they are keyed under a sentinel user that no real user id collides with.
    private const string SharedStoreKey = "";

    private readonly ServerDataLayout _layout;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ConcurrentDictionary<(string user, Type entityType), object> _stores = new();

    internal StoreRegistry(ServerDataLayout layout, ILoggerFactory loggerFactory)
    {
        _layout = layout;
        _loggerFactory = loggerFactory;
    }

    /// <summary>Gets the archetype store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archetype store. Never null.</returns>
    internal IEntityStore<Archetype> GetArchetypeStore(string userId)
    {
        return (IEntityStore<Archetype>)_stores.GetOrAdd((userId, typeof(Archetype)), _ =>
            CreateStore<Archetype>(_layout.ArchetypesRoot(userId), _layout.ArchiveArchetypesRoot(userId), new ArchetypeTypeInfo()));
    }

    /// <summary>Gets the instance store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's instance store. Never null.</returns>
    internal IEntityStore<Instance> GetInstanceStore(string userId)
    {
        return (IEntityStore<Instance>)_stores.GetOrAdd((userId, typeof(Instance)), _ =>
            CreateStore<Instance>(_layout.InstancesRoot(userId), _layout.ArchiveInstancesRoot(userId), new InstanceTypeInfo()));
    }

    /// <summary>Gets the shared archetype store.</summary>
    /// <remarks>One store serves the whole installation. Its archive mirror sits under the shared archive root.</remarks>
    /// <returns>The shared archetype store. Never null.</returns>
    internal IEntityStore<Archetype> GetSharedArchetypeStore()
    {
        return (IEntityStore<Archetype>)_stores.GetOrAdd((SharedStoreKey, typeof(Archetype)), _ =>
            CreateStore<Archetype>(_layout.SharedArchetypesRoot, _layout.ArchiveSharedArchetypesRoot, new ArchetypeTypeInfo()));
    }

    /// <summary>Gets the shared instance store.</summary>
    /// <remarks>One store serves the whole installation. Its archive mirror sits under the shared archive root.</remarks>
    /// <returns>The shared instance store. Never null.</returns>
    internal IEntityStore<Instance> GetSharedInstanceStore()
    {
        return (IEntityStore<Instance>)_stores.GetOrAdd((SharedStoreKey, typeof(Instance)), _ =>
            CreateStore<Instance>(_layout.SharedInstancesRoot, _layout.ArchiveSharedInstancesRoot, new InstanceTypeInfo()));
    }

    /// <summary>Gets the promotion store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's promotion store. Never null.</returns>
    internal IEntityStore<Promoted> GetPromotedStore(string userId)
    {
        return (IEntityStore<Promoted>)_stores.GetOrAdd((userId, typeof(Promoted)), _ =>
            CreateStore<Promoted>(_layout.PromotedRoot(userId), _layout.ArchivePromotedRoot(userId), new PromotedTypeInfo()));
    }

    /// <summary>Gets the event stream store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's event stream store. Never null.</returns>
    internal IEntityStore<EventStream> GetEventStreamStore(string userId)
    {
        return (IEntityStore<EventStream>)_stores.GetOrAdd((userId, typeof(EventStream)), _ =>
            CreateStore<EventStream>(_layout.EventStreamEntitiesRoot(userId), _layout.ArchiveEventStreamEntitiesRoot(userId), new EventStreamTypeInfo()));
    }

    /// <summary>Gets the project store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's project store. Never null.</returns>
    internal IEntityStore<Project> GetProjectStore(string userId)
    {
        return (IEntityStore<Project>)_stores.GetOrAdd((userId, typeof(Project)), _ =>
            CreateStore<Project>(_layout.ProjectsRoot(userId), _layout.ArchiveProjectsRoot(userId), new ProjectTypeInfo()));
    }

    /// <summary>Gets the MCP server definition store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's MCP server definition store. Never null.</returns>
    internal IEntityStore<McpServerDefinition> GetMcpServerStore(string userId)
    {
        return (IEntityStore<McpServerDefinition>)_stores.GetOrAdd((userId, typeof(McpServerDefinition)), _ =>
            CreateStore<McpServerDefinition>(_layout.McpServersRoot(userId), _layout.ArchiveMcpServersRoot(userId), new McpServerDefinitionTypeInfo()));
    }

    /// <summary>Gets the MCP tool definition store for a user.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's MCP tool definition store. Never null.</returns>
    internal IEntityStore<McpToolDefinition> GetMcpToolStore(string userId)
    {
        return (IEntityStore<McpToolDefinition>)_stores.GetOrAdd((userId, typeof(McpToolDefinition)), _ =>
            CreateStore<McpToolDefinition>(_layout.McpToolsRoot(userId), _layout.ArchiveMcpToolsRoot(userId), new McpToolDefinitionTypeInfo()));
    }

    private FileEntityStore<T> CreateStore<T>(string root, string archiveRoot, EntityTypeInfo<T> typeInfo)
        where T : class
    {
        Directory.CreateDirectory(root);
        return new FileEntityStore<T>(root, archiveRoot, typeInfo, _loggerFactory.CreateLogger<FileEntityStore<T>>());
    }
}
