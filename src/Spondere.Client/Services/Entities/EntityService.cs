using Spondere.Client.Policy;
using Spondere.Client.Server;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Entities;

/// <summary>The service that handles entities lifecycle and data: creation, deletion/archive, list, read, update/write</summary>
/// <remarks>
/// One class, split into one file per entity type.
/// </remarks>
public sealed partial class EntityService
{
    private readonly IEntityStore<Archetype> _archetypes;
    private readonly IEntityStore<Instance> _instances;
    private readonly IEntityStore<Promoted> _promoted;
    private readonly IEntityStore<Project> _projects;
    private readonly RemoteEventStreamService _eventStreamService;
    private readonly RemoteStreamFolders _streamFolders;
    private readonly Func<Guid?> _userIdProvider;
    private readonly NodeProvidedToolPolicy _nodeProvidedTools;

    /// <summary>Raised after an entity is created.</summary>
    public event Action<ISpondereEntity>? OnEntityCreated;

    /// <summary>Raised after an instance is updated.</summary>
    public event Action<Instance>? OnInstanceUpdated;

    /// <summary>Raised after an archetype is updated.</summary>
    public event Action<Archetype>? OnArchetypeUpdated;

    /// <summary>Raised after an archetype is deleted.</summary>
    public event Action<string>? OnArchetypeDeleted;

    /// <summary>Raised after a stream's metadata entity is deleted.</summary>
    public event Action<string>? OnEventStreamDeleted;

    /// <summary>Raised after a stream is renamed.</summary>
    public event Action<EventStream>? OnEventStreamRenamed;

    /// <summary>Raised after a stream's folder is set or cleared.</summary>
    public event Action<EventStream>? OnEventStreamFolderChanged;

    /// <summary>Raised after a stream's unread flag is set.</summary>
    public event Action<EventStream>? OnEventStreamUnreadChanged;

    /// <summary>Raised after a promotion record is deleted.</summary>
    public event Action<string>? OnPromotedDeleted;

    /// <summary>Raised after an instance is deleted.</summary>
    public event Action<string>? OnInstanceDeleted;

    /// <summary>Reads JSON in the storage format.</summary>
    internal static class StorageJson
    {
        /// <summary>Deserializes JSON text in the storage format.</summary>
        /// <param name="json">The JSON text.</param>
        /// <param name="subject">The phrase naming the input in error messages, such as "The body".</param>
        /// <returns>The value, or the message for text that is not one.</returns>
        internal static (T? Value, string? Error) TryRead<T>(string json, string subject)
        {
            try
            {
                T? value = System.Text.Json.JsonSerializer.Deserialize<T>(
                    json, Spondere.Abstractions.Infrastructure.SpondereJson.Options);
                return value is null
                    ? (default, $"{subject} is empty or not a valid {typeof(T).Name.ToLowerInvariant()} object.")
                    : (value, null);
            }
            catch (System.Text.Json.JsonException ex)
            {
                return (default, $"{subject} is not a valid {typeof(T).Name.ToLowerInvariant()}: {ex.Message}");
            }
        }
    }

    internal EntityService(
        IEntityStore<Archetype> archetypes,
        IEntityStore<Instance> instances,
        IEntityStore<Promoted> promoted,
        IEntityStore<Project> projects,
        RemoteEventStreamService eventStreamService,
        RemoteStreamFolders streamFolders,
        Func<Guid?> userIdProvider,
        NodeProvidedToolPolicy nodeProvidedTools)
    {
        _archetypes = archetypes;
        _instances = instances;
        _promoted = promoted;
        _projects = projects;
        _eventStreamService = eventStreamService;
        _streamFolders = streamFolders;
        _userIdProvider = userIdProvider;
        _nodeProvidedTools = nodeProvidedTools;
    }
}
