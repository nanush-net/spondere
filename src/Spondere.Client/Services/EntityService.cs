using Spondere.Client.Server;
using Spondere.Core.Config;
using Spondere.Core.Events;
using Spondere.Core.Graphs;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services;

// The entity service the UI uses to access real entities: archetypes,
// instances, promoted entries, and event streams. One service, one job -
// orchestrate creation, listing, and reads through the server-backed
// stores. The UI binds to the results; the orchestration (build the entity,
// call the store, list) lives here, not in the view models.
//
// Public so the UI can consume it; the constructor is internal because only
// Spondere.Client can build the server-backed stores. Registration happens
// through AddSpondereClient.
//
// Archetypes and instances: the client mints the ID (GUID) and the store
// persists it as-is. Promoted entries: same - client mints, store persists.
// Event streams: creation is a compound act on the server (entity + tape +
// StreamCreated), so it goes through RemoteEventStreamService which calls
// POST /streams. The server mints the event stream ID.
public sealed class EntityService
{
    private readonly IEntityStore<Archetype> _archetypes;
    private readonly IEntityStore<Instance> _instances;
    private readonly IEntityStore<Promoted> _promoted;
    private readonly RemoteEventStreamService _eventStreamService;
    private readonly string _userId;

    public event Action<ISpondereEntity>? OnEntityCreated;
    public event Action<Instance>? OnInstanceUpdated;
    public event Action<Archetype>? OnArchetypeUpdated;
    public event Action<string>? OnEventStreamDeleted;
    public event Action<EventStream>? OnEventStreamRenamed;
    public event Action<string>? OnPromotedDeleted;
    public event Action<string>? OnInstanceDeleted;

    internal EntityService(
        IEntityStore<Archetype> archetypes,
        IEntityStore<Instance> instances,
        IEntityStore<Promoted> promoted,
        RemoteEventStreamService eventStreamService,
        string userId)
    {
        _archetypes = archetypes;
        _instances = instances;
        _promoted = promoted;
        _eventStreamService = eventStreamService;
        _userId = userId;
    }

    public Task<IReadOnlyList<Archetype>> ListArchetypesAsync(CancellationToken cancellationToken) =>
        _archetypes.ListAsync(null, cancellationToken).AsTask();

    public async Task<Archetype> CreateArchetypeAsync(
        string? name,
        ArchetypeGraph graph,
        ConfigPageLayout layout,
        CancellationToken cancellationToken)
    {
        // Client mints the ID. Validation hash is the graph hash (D-GE-021).
        string id = Guid.NewGuid().ToString("N");
        Archetype archetype = new(
            id,
            name,
            graph,
            layout,
            validationHash: graph.GraphHash);

        archetype = await _archetypes.CreateAsync(archetype, cancellationToken).AsTask();
        OnEntityCreated?.Invoke(archetype);
        return archetype;
    }

    public Task<IReadOnlyList<Instance>> ListInstancesAsync(CancellationToken cancellationToken) =>
        _instances.ListAsync(null, cancellationToken).AsTask();

    // Read entities by ID. Null return = not found (expected failure is data).
    public Task<Archetype?> GetArchetypeAsync(string id, CancellationToken cancellationToken) =>
        _archetypes.ReadAsync(id, cancellationToken).AsTask();

    public Task<Instance?> GetInstanceAsync(string id, CancellationToken cancellationToken) =>
        _instances.ReadAsync(id, cancellationToken).AsTask();

    public async Task<Instance> CreateInstanceAsync(
        string? name,
        string archetypeRef,
        Profile profile,
        string? description,
        CancellationToken cancellationToken)
    {
        // Client mints the ID. Visibility/taxonomy default for a local
        // vertical-slice instance; not surfaced in the UI yet.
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

    // Update an existing instance in place (same fields, new Profile). The
    // single instance-mutation path - config edits route here. Fires
    // OnInstanceUpdated so the roster cache reflects the change.
    public async Task<Instance> UpdateInstanceAsync(Instance instance, CancellationToken cancellationToken)
    {
        Instance updated = await _instances.UpdateAsync(instance, cancellationToken).AsTask();
        OnInstanceUpdated?.Invoke(updated);
        return updated;
    }

    // Rename: read-modify-write of the instance's Name, preserving every other
    // field. Null when the instance no longer exists (expected - a concurrent
    // archive). The instance Name is the single shared label (D-CS-051).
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

    // Update an existing archetype in place. The single archetype-mutation
    // path - editor saves route here. Fires OnArchetypeUpdated so the catalog
    // cache reflects the change.
    public async Task<Archetype> UpdateArchetypeAsync(Archetype archetype, CancellationToken cancellationToken)
    {
        Archetype updated = await _archetypes.UpdateAsync(archetype, cancellationToken).AsTask();
        OnArchetypeUpdated?.Invoke(updated);
        return updated;
    }

    // --- Promoted (per-user roster entries, D-CS-012/D-CS-022) ---

    public Task<IReadOnlyList<Promoted>> ListPromotedAsync(CancellationToken cancellationToken) =>
        _promoted.ListAsync(null, cancellationToken).AsTask();

    public async Task<Promoted> CreatePromotedAsync(
        string instanceRef,
        CancellationToken cancellationToken)
    {
        // Client mints the ID. No display metadata - the instance's own Name
        // (D-CS-051) is the single label.
        string id = Guid.NewGuid().ToString("N");
        Promoted promoted = new(id, userId: _userId, instanceRef);

        promoted = await _promoted.CreateAsync(promoted, cancellationToken).AsTask();
        OnEntityCreated?.Invoke(promoted);
        return promoted;
    }

    // Un-promote: removes the per-user promoted entry. The Instance and its
    // streams are untouched - promotion is a separate per-user layer
    // (D-CS-012/D-CS-022). Fires OnPromotedDeleted with the promoted ID so the
    // roster drops the entry.
    public async Task<bool> DeletePromotedAsync(string promotedId, CancellationToken cancellationToken)
    {
        bool deleted = await _promoted.DeleteAsync(promotedId, cancellationToken).AsTask();
        if (deleted)
            OnPromotedDeleted?.Invoke(promotedId);
        return deleted;
    }

    // --- Event streams (server-side compound creation) ---

    public Task<IReadOnlyList<EventStream>> ListEventStreamsAsync(string? instanceRef, CancellationToken cancellationToken) =>
        _eventStreamService.ListAsync(instanceRef, cancellationToken);

    // Read a single event stream by ID. Null when not found (expected - a
    // concurrent archive). GET /streams/{id} on the server.
    public Task<EventStream?> GetEventStreamAsync(string id, CancellationToken cancellationToken) =>
        _eventStreamService.ReadAsync(id, cancellationToken);

    public async Task<EventStream> CreateEventStreamAsync(
        string name,
        string? instanceRef,
        CancellationToken cancellationToken)
    {
        // Server mints the ID and performs the compound creation (entity +
        // tape + StreamCreated). The client receives the created EventStream.
        EventStream stream = await _eventStreamService.CreateAsync(name, instanceRef, cancellationToken);
        OnEntityCreated?.Invoke(stream);
        return stream;
    }

    // Rename: mutates the stream's name on the server, preserving instanceRef.
    // Null when the stream no longer exists (expected - a concurrent delete).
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

    // Archive: removes the stream metadata entity from the server. The tape
    // file remains on disk (audit trail is immutable). Fires OnEventStreamDeleted
    // with the stream ID so the roster can remove it from the UI.
    public async Task<bool> DeleteEventStreamAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        bool deleted = await _eventStreamService.DeleteAsync(eventStreamId, cancellationToken);
        if (deleted)
            OnEventStreamDeleted?.Invoke(eventStreamId);
        return deleted;
    }

    // --- Instance teardown ---

    // Archive an instance and everything that references it: its streams
    // (metadata removed, tapes preserved on disk - same path as the per-stream
    // archive) and its promoted entries (per-user roster rows, D-CS-012/D-CS-022).
    // Each sub-delete rides its existing push event, so the roster and catalog
    // update without a full refetch. The instance entity is removed last and
    // fires OnInstanceDeleted with its ID.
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
