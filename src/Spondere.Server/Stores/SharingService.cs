using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Publishes, copies, and archives shared archetypes and instances.</summary>
/// <remarks>
/// Publishing moves the entity file from the caller's private store to the shared store. The move is the only
/// ownership transfer: the entity's id, and everything referencing it, survives. The owner id is stamped before
/// the move, so an interrupted publish leaves a private entity carrying an owner id rather than a shared file
/// without one.
/// <para>
/// Publishing an instance is refused when its profile references client-scope pool entries, because those
/// references resolve only on the authoring machine. Archetypes carry no profile and publish unconditionally.
/// </para>
/// <para>
/// Copying never mutates the shared entity. The copy lands in the caller's private store under a fresh id with
/// no owner and a cleared public flag.
/// </para>
/// </remarks>
internal sealed class SharingService
{
    private readonly StoreRegistry _registry;
    private readonly ServerDataLayout _layout;
    private readonly ILogger<SharingService> _logger;

    /// <summary>The deepest object nesting the client-scope scan follows.</summary>
    private const int MaxScanDepth = 2;

    /// <summary>Creates the sharing service.</summary>
    /// <param name="registry">The store registry that resolves the private and shared stores.</param>
    /// <param name="layout">The server's data layout, used to build the paths the file move crosses.</param>
    /// <param name="logger">The logger for publish and archive events.</param>
    internal SharingService(StoreRegistry registry, ServerDataLayout layout, ILogger<SharingService> logger)
    {
        _registry = registry;
        _layout = layout;
        _logger = logger;
    }

    /// <summary>Publishes a private entity to the shared store.</summary>
    /// <remarks>
    /// The entity is read from the caller's private store, so the caller owns it by location. A stamped owner id
    /// naming a different user refuses the publish. Instances are scanned for client-scope pool references and
    /// refused when any are found. The owner id is stamped and persisted before the file moves.
    /// </remarks>
    /// <param name="userId">Id of the publishing user.</param>
    /// <param name="kind">The kind of entity to publish.</param>
    /// <param name="id">Id of the entity to publish.</param>
    /// <param name="cancellationToken">Cancels the publish.</param>
    /// <returns>The outcome of the publish. Never null.</returns>
    internal ValueTask<PublishResult> PublishAsync(
        string userId,
        SharedEntityKind kind,
        string id,
        CancellationToken cancellationToken)
        => kind switch
        {
            SharedEntityKind.Archetype => PublishEntityAsync(
                _registry.GetArchetypeStore(userId),
                userId,
                id,
                Path.Combine(_layout.ArchetypesRoot(userId), $"{id}.json"),
                Path.Combine(_layout.SharedArchetypesRoot, $"{id}.json"),
                static _ => (IReadOnlyList<string>)[],
                static (archetype, owner) => new Archetype(
                    archetype.Id,
                    archetype.Name,
                    archetype.Graph,
                    archetype.Layout,
                    archetype.ValidationHash,
                    archetype.Projections,
                    archetype.ControlTriggerBindings,
                    archetype.EntryNodeId,
                    archetype.Notes,
                    owner),
                cancellationToken),
            SharedEntityKind.Instance => PublishEntityAsync(
                _registry.GetInstanceStore(userId),
                userId,
                id,
                Path.Combine(_layout.InstancesRoot(userId), $"{id}.json"),
                Path.Combine(_layout.SharedInstancesRoot, $"{id}.json"),
                static instance => FindClientPoolRefs(instance.Profile),
                static (instance, owner) => new Instance(
                    instance.Id,
                    instance.Name,
                    instance.ArchetypeRef,
                    instance.Profile,
                    isPublic: true,
                    instance.Description,
                    instance.Category,
                    instance.Tags,
                    instance.StreamFolders,
                    owner),
                cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown shared entity kind."),
        };

    /// <summary>Copies a shared entity into the caller's private store.</summary>
    /// <remarks>
    /// The copy gets a fresh id, a null owner id, and a cleared public flag. For an instance, <paramref name="alsoCopyArchetype"/>
    /// first copies the referenced archetype under a fresh id and points the copied instance at the copy; otherwise
    /// the copied instance keeps its reference to the shared archetype unchanged. When the referenced archetype is
    /// not in the shared store, the copy is refused as a whole so the copy never points at a missing or archived archetype.
    /// </remarks>
    /// <param name="userId">Id of the copying user.</param>
    /// <param name="kind">The kind of entity to copy.</param>
    /// <param name="id">Id of the shared entity to copy.</param>
    /// <param name="alsoCopyArchetype">Whether an instance copy also copies the referenced archetype. Ignored for archetypes.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>The outcome of the copy. Never null.</returns>
    internal async ValueTask<CopyEntityResult> CopyToPrivateAsync(
        string userId,
        SharedEntityKind kind,
        string id,
        bool alsoCopyArchetype,
        CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case SharedEntityKind.Archetype:
                Archetype? copied = await CopyArchetypeToPrivateAsync(userId, id, cancellationToken);

                if (copied is null)
                    return new CopyEntityResult.NotFound();

                return new CopyEntityResult.Copied(copied);

            case SharedEntityKind.Instance:
                Instance? sharedInstance = await _registry.GetSharedInstanceStore().ReadAsync(id, cancellationToken);

                if (sharedInstance is null)
                    return new CopyEntityResult.NotFound();

                string archetypeRef = sharedInstance.ArchetypeRef;

                if (alsoCopyArchetype)
                {
                    Archetype? createdReferenced = await CopyArchetypeToPrivateAsync(userId, archetypeRef, cancellationToken);

                    if (createdReferenced is null)
                        return new CopyEntityResult.NotFound();

                    archetypeRef = createdReferenced.Id;
                }

                Instance instanceCopy = new(
                    EntityIds.NewId(),
                    sharedInstance.Name,
                    archetypeRef,
                    sharedInstance.Profile,
                    isPublic: false,
                    sharedInstance.Description,
                    sharedInstance.Category,
                    sharedInstance.Tags,
                    sharedInstance.StreamFolders,
                    ownerId: null);

                Instance createdInstance = await _registry.GetInstanceStore(userId).CreateAsync(instanceCopy, cancellationToken);
                _logger.LogInformation("Copied shared instance {SourceId} to private instance {CopyId} for user {UserId}", id, createdInstance.Id, userId);
                return new CopyEntityResult.Copied(createdInstance);

            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown shared entity kind.");
        }
    }

    /// <summary>Copies a shared archetype into the caller's private store under a fresh id.</summary>
    /// <remarks>The copy carries no owner and no public flag. The shared archetype stays in place.</remarks>
    /// <param name="userId">Id of the copying user.</param>
    /// <param name="sourceId">Id of the shared archetype to copy.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>The private copy, or null when no shared archetype holds <paramref name="sourceId"/>.</returns>
    private async ValueTask<Archetype?> CopyArchetypeToPrivateAsync(string userId, string sourceId, CancellationToken cancellationToken)
    {
        Archetype? source = await _registry.GetSharedArchetypeStore().ReadAsync(sourceId, cancellationToken);

        if (source is null)
            return null;

        Archetype copy = new(
            EntityIds.NewId(),
            source.Name,
            source.Graph,
            source.Layout,
            source.ValidationHash,
            source.Projections,
            source.ControlTriggerBindings,
            source.EntryNodeId,
            source.Notes,
            ownerId: null);

        Archetype created = await _registry.GetArchetypeStore(userId).CreateAsync(copy, cancellationToken);
        _logger.LogInformation("Copied shared archetype {SourceId} to private archetype {CopyId} for user {UserId}", sourceId, created.Id, userId);
        return created;
    }

    /// <summary>Archives a shared entity into the shared archive mirror.</summary>
    /// <remarks>
    /// Archiving moves the shared entity file into the shared archive mirror and never deletes it. The caller
    /// must hold the admin role.
    /// </remarks>
    /// <param name="isAdmin">Whether the caller holds the admin role. Checked here as well as at the endpoint.</param>
    /// <param name="kind">The kind of entity to archive.</param>
    /// <param name="id">Id of the shared entity to archive.</param>
    /// <param name="cancellationToken">Cancels the archive.</param>
    /// <returns>True when a shared entity held the id and was archived; false when none did.</returns>
    /// <exception cref="SharedEntityForbiddenException"><paramref name="isAdmin"/> is false.</exception>
    internal async ValueTask<bool> ArchiveSharedAsync(
        bool isAdmin,
        SharedEntityKind kind,
        string id,
        CancellationToken cancellationToken)
    {
        if (!isAdmin)
            throw new SharedEntityForbiddenException("Archiving a shared entity requires the admin role.");

        bool archived = kind switch
        {
            SharedEntityKind.Archetype => await _registry.GetSharedArchetypeStore().DeleteAsync(id, cancellationToken),
            SharedEntityKind.Instance => await _registry.GetSharedInstanceStore().DeleteAsync(id, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown shared entity kind."),
        };

        if (archived)
            _logger.LogInformation("Archived shared {Kind} {EntityId}", kind, id);

        return archived;
    }

    /// <summary>Publishes one entity of a given kind.</summary>
    /// <remarks>
    /// The owner id is stamped and persisted before the file moves to the shared store. The stamp is what lets a
    /// reader authorize against the shared copy without consulting any index.
    /// </remarks>
    /// <typeparam name="T">The entity type to publish.</typeparam>
    /// <param name="userStore">The caller's private store.</param>
    /// <param name="userId">Id of the publishing user.</param>
    /// <param name="id">Id of the entity to publish.</param>
    /// <param name="privatePath">Path of the entity file in the private store.</param>
    /// <param name="sharedPath">Path the entity file moves to in the shared store.</param>
    /// <param name="findClientPoolRefs">Returns the client-scope pool references in the entity, or an empty list when none apply.</param>
    /// <param name="stamp">Produces the stamped copy to persist before the move.</param>
    /// <param name="cancellationToken">Cancels the publish.</param>
    /// <returns>The outcome of the publish. Never null.</returns>
    private async ValueTask<PublishResult> PublishEntityAsync<T>(
        IEntityStore<T> userStore,
        string userId,
        string id,
        string privatePath,
        string sharedPath,
        Func<T, IReadOnlyList<string>> findClientPoolRefs,
        Func<T, string, T> stamp,
        CancellationToken cancellationToken) where T : class, IOwnedEntity
    {
        T? entity = await userStore.ReadAsync(id, cancellationToken);

        if (entity is null)
            return new PublishResult.NotFound();

        if (entity.OwnerId is not null && entity.OwnerId != userId)
            return new PublishResult.NotOwner();

        IReadOnlyList<string> offendingKeys = findClientPoolRefs(entity);

        if (offendingKeys.Count > 0)
            return new PublishResult.RefusedLocalPoolRefs(offendingKeys);

        T stamped = stamp(entity, userId);
        await userStore.UpdateAsync(stamped, cancellationToken);
        await FileMover.MoveAsync(privatePath, sharedPath, cancellationToken);

        _logger.LogInformation("Published {EntityType} {EntityId} for user {UserId}", typeof(T).Name, id, userId);
        return new PublishResult.Published(stamped);
    }

    /// <summary>Collects the profile keys whose values reference client-scope pool entries.</summary>
    /// <remarks>
    /// Pool references reach the profile as strings carrying the scope prefix, either directly or nested one
    /// level inside an object value. A deeper nesting does not name a pool and is not scanned.
    /// </remarks>
    /// <summary>Collects the profile keys whose values reference client-scope pool entries.</summary>
    /// <remarks>
    /// Pool references reach the profile as strings carrying the scope prefix, either directly or nested inside
    /// an object value. Object nesting is followed up to <see cref="MaxScanDepth"/> levels.
    /// </remarks>
    /// <param name="profile">The profile to scan.</param>
    /// <returns>The offending keys, in profile order. Empty when none. Never null.</returns>
    private static IReadOnlyList<string> FindClientPoolRefs(Profile profile)
    {
        List<string> offending = [];

        foreach (KeyValuePair<string, ConfigEntry> entry in profile.Values)
        {
            if (entry.Value.Source != ConfigSource.Pool)
                continue;

            if (ValueReferencesClientScope(entry.Value.Value, depth: 0))
                offending.Add(entry.Key);
        }

        return offending;
    }

    /// <summary>Reports whether a value references a client-scope pool entry.</summary>
    /// <remarks>
    /// Pool references reach the profile as strings carrying the scope prefix, either directly or nested inside
    /// an object value. Strings are inspected at any depth reached within the depth limit.
    /// </remarks>
    /// <param name="value">The value to inspect. A JSON value read from a persisted profile, or a raw string.</param>
    /// <param name="depth">How deeply nested the value is. Object properties are followed up to <see cref="MaxScanDepth"/> levels.</param>
    /// <returns>True when a client-scope reference is found.</returns>
    private static bool ValueReferencesClientScope(object? value, int depth)
    {
        switch (value)
        {
            case string text:
                return IsClientScopeRef(text);
            case JsonElement { ValueKind: JsonValueKind.String } element:
                return IsClientScopeRef(element.GetString());
            case JsonElement { ValueKind: JsonValueKind.Object } element when depth < MaxScanDepth:
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (ValueReferencesClientScope(property.Value, depth + 1))
                        return true;
                }

                return false;
            default:
                return false;
        }
    }

    /// <summary>Reports whether a string names a client-scope pool entry.</summary>
    /// <param name="value">The string to inspect.</param>
    /// <returns>True when the string carries the client scope prefix.</returns>
    private static bool IsClientScopeRef(string? value)
        => value is not null
            && value.StartsWith(PoolReferenceId.ScopeToken(ComponentScope.Client) + PoolReferenceId.Separator, StringComparison.Ordinal);
}
