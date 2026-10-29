using Spondere.Client.Server;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Graphs;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services;

/// <summary>The UI's seam onto real entities: archetypes, instances, promoted entries, and event streams.</summary>
/// <remarks>
/// One service with one job: orchestrate creation, listing, and reads through the server-backed stores. The UI
/// binds to the results, and the orchestration lives here rather than in the view models.
/// The client mints an archetype's, an instance's, and a promotion record's id, and the store persists it as
/// given. An event stream is different: its creation is a compound act on the server, so the server mints its
/// id.
/// </remarks>
public sealed class EntityService
{
    private readonly IEntityStore<Archetype> _archetypes;
    private readonly IEntityStore<Instance> _instances;
    private readonly IEntityStore<Promoted> _promoted;
    private readonly RemoteEventStreamService _eventStreamService;
    private readonly Func<Guid?> _userIdProvider;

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

    /// <summary>Raised after a promotion record is deleted.</summary>
    public event Action<string>? OnPromotedDeleted;

    /// <summary>Raised after an instance is deleted.</summary>
    public event Action<string>? OnInstanceDeleted;

    internal EntityService(
        IEntityStore<Archetype> archetypes,
        IEntityStore<Instance> instances,
        IEntityStore<Promoted> promoted,
        RemoteEventStreamService eventStreamService,
        Func<Guid?> userIdProvider)
    {
        _archetypes = archetypes;
        _instances = instances;
        _promoted = promoted;
        _eventStreamService = eventStreamService;
        _userIdProvider = userIdProvider;
    }

    /// <summary>Lists every archetype.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The archetypes. Empty when none exist. Never null.</returns>
    public Task<IReadOnlyList<Archetype>> ListArchetypesAsync(CancellationToken cancellationToken) =>
        _archetypes.ListAsync(null, cancellationToken).AsTask();

    /// <summary>Creates an archetype.</summary>
    /// <remarks>The client mints the id, and the validation hash is the graph's hash.</remarks>
    /// <param name="name">The archetype's name, or null.</param>
    /// <param name="graph">The graph topology.</param>
    /// <param name="layout">The config page layout.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <param name="projections">Projection ids the archetype uses, or null when it declares none.</param>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <returns>The created archetype. Never null.</returns>
    public async Task<Archetype> CreateArchetypeAsync(
        string? name,
        ArchetypeGraph graph,
        ConfigPageLayout layout,
        CancellationToken cancellationToken,
        IReadOnlyList<string>? projections = null,
        ControlTriggerBindings? controlTriggerBindings = null)
    {
        string id = Guid.NewGuid().ToString("N");
        Archetype archetype = new(
            id,
            name,
            graph,
            layout,
            validationHash: graph.GraphHash,
            projections: projections,
            controlTriggerBindings: controlTriggerBindings);

        archetype = await _archetypes.CreateAsync(archetype, cancellationToken).AsTask();
        OnEntityCreated?.Invoke(archetype);
        return archetype;
    }

    /// <summary>Lists every instance.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The instances. Empty when none exist. Never null.</returns>
    public Task<IReadOnlyList<Instance>> ListInstancesAsync(CancellationToken cancellationToken) =>
        _instances.ListAsync(null, cancellationToken).AsTask();

    /// <summary>Reads an archetype by id.</summary>
    /// <param name="id">The archetype's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The archetype, or null when it does not exist, which is an expected outcome.</returns>
    public Task<Archetype?> GetArchetypeAsync(string id, CancellationToken cancellationToken) =>
        _archetypes.ReadAsync(id, cancellationToken).AsTask();

    /// <summary>Reads an instance by id.</summary>
    /// <param name="id">The instance's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The instance, or null when it does not exist, which is an expected outcome.</returns>
    public Task<Instance?> GetInstanceAsync(string id, CancellationToken cancellationToken) =>
        _instances.ReadAsync(id, cancellationToken).AsTask();

    /// <summary>Creates an instance from an archetype and a profile.</summary>
    /// <remarks>The client mints the id. The instance is private with no category or tags.</remarks>
    /// <param name="name">The instance's name, or null.</param>
    /// <param name="archetypeRef">Id of the archetype to build from.</param>
    /// <param name="profile">The instance's config values.</param>
    /// <param name="description">The instance's description, or null.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <returns>The created instance. Never null.</returns>
    public async Task<Instance> CreateInstanceAsync(
        string? name,
        string archetypeRef,
        Profile profile,
        string? description,
        CancellationToken cancellationToken)
    {
        string id = Guid.NewGuid().ToString("N");
        Instance instance = new(
            id,
            name,
            archetypeRef,
            profile,
            isPublic: false,
            description,
            category: null,
            tags: []);

        instance = await _instances.CreateAsync(instance, cancellationToken).AsTask();
        OnEntityCreated?.Invoke(instance);
        return instance;
    }

    /// <summary>Updates an instance in place.</summary>
    /// <remarks>The single instance-mutation path, which config edits route through. Raises the instance-updated event so the roster cache reflects the change.</remarks>
    /// <param name="instance">The instance to persist.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The persisted instance. Never null.</returns>
    public async Task<Instance> UpdateInstanceAsync(Instance instance, CancellationToken cancellationToken)
    {
        Instance updated = await _instances.UpdateAsync(instance, cancellationToken).AsTask();
        OnInstanceUpdated?.Invoke(updated);
        return updated;
    }

    /// <summary>Renames an instance, preserving every other field.</summary>
    /// <remarks>The instance's name is the single label every surface reads.</remarks>
    /// <param name="instanceId">Id of the instance to rename.</param>
    /// <param name="name">The new name.</param>
    /// <param name="cancellationToken">Cancels the read and write.</param>
    /// <returns>The renamed instance, or null when the instance no longer exists, as a concurrent archive leaves it.</returns>
    public async Task<Instance?> RenameInstanceAsync(
        string instanceId,
        string name,
        CancellationToken cancellationToken)
    {
        Instance? existing = await _instances.ReadAsync(instanceId, cancellationToken).AsTask();
        if (existing is null)
            return null;

        Instance renamed = new(
            existing.Id,
            name,
            existing.ArchetypeRef,
            existing.Profile,
            existing.IsPublic,
            existing.Description,
            existing.Category,
            existing.Tags);

        return await UpdateInstanceAsync(renamed, cancellationToken);
    }

    /// <summary>Sets an instance's description, preserving every other field.</summary>
    /// <remarks>The description is descriptive text about the instance - not part of its profile, so it never affects resolution or validation.</remarks>
    /// <param name="instanceId">Id of the instance to update.</param>
    /// <param name="description">The new description, or null to clear it.</param>
    /// <param name="cancellationToken">Cancels the read and write.</param>
    /// <returns>The updated instance, or null when the instance no longer exists, as a concurrent archive leaves it.</returns>
    public async Task<Instance?> UpdateInstanceDescriptionAsync(
        string instanceId,
        string? description,
        CancellationToken cancellationToken)
    {
        Instance? existing = await _instances.ReadAsync(instanceId, cancellationToken).AsTask();
        if (existing is null)
            return null;

        Instance updated = new(
            existing.Id,
            existing.Name,
            existing.ArchetypeRef,
            existing.Profile,
            existing.IsPublic,
            description,
            existing.Category,
            existing.Tags);

        return await UpdateInstanceAsync(updated, cancellationToken);
    }

    /// <summary>Updates an archetype in place.</summary>
    /// <remarks>The single archetype-mutation path, which editor saves route through. Raises the archetype-updated event so the catalog cache reflects the change.</remarks>
    /// <param name="archetype">The archetype to persist.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The persisted archetype. Never null.</returns>
    public async Task<Archetype> UpdateArchetypeAsync(Archetype archetype, CancellationToken cancellationToken)
    {
        Archetype updated = await _archetypes.UpdateAsync(archetype, cancellationToken).AsTask();
        OnArchetypeUpdated?.Invoke(updated);
        return updated;
    }

    /// <summary>Deletes an archetype.</summary>
    /// <remarks>
    /// Only an archetype no instance references is deleted: an instance is built from its archetype, so removing
    /// the archetype would leave the instance with nothing to resolve. The caller reports the refusal, because
    /// the user has to remove or repoint the instances first.
    /// </remarks>
    /// <param name="archetypeId">Id of the archetype to delete.</param>
    /// <param name="cancellationToken">Cancels the reads and the delete.</param>
    /// <returns>The outcome. Never null.</returns>
    public async Task<DeleteArchetypeResult> DeleteArchetypeAsync(
        string archetypeId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Instance> instances = await _instances.ListAsync(null, cancellationToken).AsTask();
        IReadOnlyList<string> referencing = instances
            .Where(i => i.ArchetypeRef == archetypeId)
            .Select(i => i.Id)
            .ToList();

        if (referencing.Count > 0)
            return DeleteArchetypeResult.Referenced(referencing);

        bool deleted = await _archetypes.DeleteAsync(archetypeId, cancellationToken).AsTask();
        if (deleted)
            OnArchetypeDeleted?.Invoke(archetypeId);

        return deleted ? DeleteArchetypeResult.Deleted() : DeleteArchetypeResult.Missing();
    }

    /// <summary>Lists the current user's promotion records.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The promotion records. Empty when the user promoted nothing. Never null.</returns>
    public Task<IReadOnlyList<Promoted>> ListPromotedAsync(CancellationToken cancellationToken) =>
        _promoted.ListAsync(null, cancellationToken).AsTask();

    /// <summary>Adds an instance to the current user's roster.</summary>
    /// <remarks>The client mints the id. The record carries no display metadata, because the instance's own name is the label.</remarks>
    /// <param name="instanceRef">Id of the instance to add.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <returns>The created promotion record. Never null.</returns>
    public async Task<Promoted> CreatePromotedAsync(
        string instanceRef,
        CancellationToken cancellationToken)
    {
        // The record names the user whose roster it belongs to, and the server writes it under that user's
        // directory, so the id has to be the one the session is authenticated as - not a configured default.
        Guid userId = _userIdProvider()
            ?? throw new InvalidOperationException("A promotion record needs a signed-in user.");

        string id = Guid.NewGuid().ToString("N");
        Promoted promoted = new(id, userId: userId.ToString(), instanceRef);

        promoted = await _promoted.CreateAsync(promoted, cancellationToken).AsTask();
        OnEntityCreated?.Invoke(promoted);
        return promoted;
    }

    /// <summary>Removes an instance from the current user's roster.</summary>
    /// <remarks>Promotion is a separate per-user layer, so the instance and its streams are untouched.</remarks>
    /// <param name="promotedId">Id of the promotion record to remove.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <returns>True when the record was deleted; false when it did not exist.</returns>
    public async Task<bool> DeletePromotedAsync(string promotedId, CancellationToken cancellationToken)
    {
        bool deleted = await _promoted.DeleteAsync(promotedId, cancellationToken).AsTask();
        if (deleted)
            OnPromotedDeleted?.Invoke(promotedId);
        return deleted;
    }

    /// <summary>Lists event streams, optionally filtered by instance.</summary>
    /// <param name="instanceRef">Instance reference to filter by, or null to list every stream.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The matching streams. Empty when none match. Never null.</returns>
    public Task<IReadOnlyList<EventStream>> ListEventStreamsAsync(string? instanceRef, CancellationToken cancellationToken) =>
        _eventStreamService.ListAsync(instanceRef, cancellationToken);

    /// <summary>Reads an event stream's metadata by id.</summary>
    /// <param name="id">Id of the stream to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stream, or null when it does not exist, as a concurrent archive leaves it.</returns>
    public Task<EventStream?> GetEventStreamAsync(string id, CancellationToken cancellationToken) =>
        _eventStreamService.ReadAsync(id, cancellationToken);

    /// <summary>Creates an event stream.</summary>
    /// <remarks>The server mints the id and performs the compound creation of the metadata entity, the tape, and the stream-created event.</remarks>
    /// <param name="name">The stream's display name.</param>
    /// <param name="instanceRef">The instance the stream relates to, or null.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <returns>The created stream. Never null.</returns>
    public async Task<EventStream> CreateEventStreamAsync(
        string name,
        string? instanceRef,
        CancellationToken cancellationToken)
    {
        EventStream stream = await _eventStreamService.CreateAsync(name, instanceRef, cancellationToken);
        OnEntityCreated?.Invoke(stream);
        return stream;
    }

    /// <summary>Renames an event stream, preserving its instance reference.</summary>
    /// <param name="eventStreamId">Id of the stream to rename.</param>
    /// <param name="name">The new display name.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The renamed stream, or null when it no longer exists, as a concurrent delete leaves it.</returns>
    public async Task<EventStream?> RenameEventStreamAsync(
        string eventStreamId,
        string name,
        CancellationToken cancellationToken)
    {
        EventStream? renamed = await _eventStreamService.RenameAsync(eventStreamId, name, cancellationToken);
        if (renamed is not null)
            OnEventStreamRenamed?.Invoke(renamed);
        return renamed;
    }

    /// <summary>Saves an event stream's pane arrangement.</summary>
    /// <remarks>
    /// The arrangement is view state the user set, so it is written to the stream entity rather than kept beside it.
    /// No event is raised: the browser that saved it already shows it, and a second browser picking up a stale
    /// arrangement is rare enough to leave until a notifier exists.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to update.</param>
    /// <param name="paneLayout">The arrangement as an opaque JSON string, or null to clear it.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated stream, or null when it no longer exists, as a concurrent delete leaves it.</returns>
    public Task<EventStream?> UpdateEventStreamPaneLayoutAsync(
        string eventStreamId,
        string? paneLayout,
        CancellationToken cancellationToken)
        => _eventStreamService.UpdatePaneLayoutAsync(eventStreamId, paneLayout, cancellationToken);

    /// <summary>Deletes an event stream's metadata entity.</summary>
    /// <remarks>The tape file remains on disk, because the audit trail is immutable. Raises the stream-deleted event so the roster can drop it.</remarks>
    /// <param name="eventStreamId">Id of the stream to delete.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <returns>True when the entity was deleted; false when it did not exist.</returns>
    public async Task<bool> DeleteEventStreamAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        bool deleted = await _eventStreamService.DeleteAsync(eventStreamId, cancellationToken);
        if (deleted)
            OnEventStreamDeleted?.Invoke(eventStreamId);
        return deleted;
    }

    /// <summary>Archives an instance and everything that references it.</summary>
    /// <remarks>
    /// Removes the instance's streams, whose metadata goes and whose tapes stay, and its promotion records. Each
    /// removal raises its own event, so the roster and catalog update without a refetch. The instance entity is
    /// removed last.
    /// </remarks>
    /// <param name="instanceId">Id of the instance to archive.</param>
    /// <param name="cancellationToken">Cancels the removals.</param>
    /// <returns>True when the instance was deleted; false when it did not exist.</returns>
    public async Task<bool> DeleteInstanceAsync(string instanceId, CancellationToken cancellationToken)
    {
        IReadOnlyList<EventStream> streams = await _eventStreamService.ListAsync(instanceId, cancellationToken);
        foreach (EventStream stream in streams)
            await DeleteEventStreamAsync(stream.Id, cancellationToken);

        IReadOnlyList<Promoted> promoted = await _promoted.ListAsync(null, cancellationToken).AsTask();
        foreach (Promoted entry in promoted.Where(p => p.InstanceRef == instanceId))
            await DeletePromotedAsync(entry.Id, cancellationToken);

        bool deleted = await _instances.DeleteAsync(instanceId, cancellationToken).AsTask();
        if (deleted)
            OnInstanceDeleted?.Invoke(instanceId);
        return deleted;
    }
}
