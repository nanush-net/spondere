using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Publishes, copies, and archives shared archetypes and instances.</summary>
/// <remarks>
/// Publishing moves the entity file from the caller's private store to the shared store, together with the
/// instance's tool and dispatch policy files. The move is the only ownership transfer: the entity's id, and
/// everything referencing it, survives. The owner id is stamped before the move, so an interrupted publish
/// leaves a private entity carrying an owner id rather than a shared file without one. A publish that fails
/// partway through rolls back everything that already moved.
/// A bundle is an archetype and the instances that reference it, published as one unit so a shared instance never
/// points at a private archetype. Single-entity publishes run the same machinery with one entity.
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
    /// refused when any are found. The owner id is stamped and persisted before the file moves; a publish that
    /// fails partway through is rolled back as if nothing moved.
    /// </remarks>
    /// <param name="userId">Id of the publishing user.</param>
    /// <param name="kind">The kind of entity to publish.</param>
    /// <param name="id">Id of the entity to publish.</param>
    /// <param name="cancellationToken">Cancels the publish.</param>
    /// <returns>The outcome of the publish. Never null.</returns>
    internal async ValueTask<PublishResult> PublishAsync(
        string userId,
        SharedEntityKind kind,
        string id,
        CancellationToken cancellationToken)
    {
        PublishCoreOutcome outcome = kind switch
        {
            SharedEntityKind.Archetype => await PublishCoreAsync(userId, id, [], cancellationToken),
            SharedEntityKind.Instance => await PublishCoreAsync(userId, null, [id], cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown shared entity kind."),
        };

        return outcome switch
        {
            PublishCoreOutcome.Published published => published.Archetype is not null
                ? new PublishResult.Published(published.Archetype)
                : new PublishResult.Published(published.Instances[0]),
            PublishCoreOutcome.Refused refused => refused.Kind switch
            {
                PublishFailureKind.NotFound => new PublishResult.NotFound(),
                PublishFailureKind.NotOwner => new PublishResult.NotOwner(),
                PublishFailureKind.PoolRefs => new PublishResult.RefusedLocalPoolRefs(refused.OffendingKeys),
                _ => throw new InvalidOperationException("Unknown publish refusal kind."),
            },
            PublishCoreOutcome.RolledBack rolledBack => new PublishResult.Failed(rolledBack.Reason),
            PublishCoreOutcome.RollbackFailed rolledBack => new PublishResult.Failed(rolledBack.Reason),
            _ => throw new InvalidOperationException("Unknown publish outcome."),
        };
    }

    /// <summary>Publishes an archetype and its instances as one unit.</summary>
    /// <remarks>
    /// Everything is validated before anything moves: every entity must exist, be owned by the caller or
    /// unowned, and carry no client-scope pool reference. A failure moved nothing.
    /// <para>
    /// The commit moves the archetype first and then each instance. If any move fails, every move already made
    /// is undone in reverse order: each shared file is moved back to the caller's private store and rewritten
    /// with the original owner. A rollback that itself fails is reported with the names of the entities left
    /// behind; nothing ever stays published silently.
    /// </para>
    /// </remarks>
    /// <param name="userId">Id of the publishing user.</param>
    /// <param name="archetypeId">Id of the archetype to publish.</param>
    /// <param name="instanceIds">Ids of the instances to publish with it. Duplicates are ignored.</param>
    /// <param name="cancellationToken">Cancels the publish.</param>
    /// <returns>The outcome of the publish. Never null.</returns>
    internal async ValueTask<PublishBundleResult> PublishBundleAsync(
        string userId,
        string archetypeId,
        IReadOnlyList<string> instanceIds,
        CancellationToken cancellationToken)
    {
        PublishCoreOutcome outcome = await PublishCoreAsync(userId, archetypeId, instanceIds, cancellationToken);

        return outcome switch
        {
            PublishCoreOutcome.Published published => new PublishBundleResult.Published(published.Archetype!, published.Instances),
            PublishCoreOutcome.Refused refused => new PublishBundleResult.Refused(refused.Reason),
            PublishCoreOutcome.RolledBack rolledBack => new PublishBundleResult.RolledBack(rolledBack.Reason),
            PublishCoreOutcome.RollbackFailed rolledBack => new PublishBundleResult.RollbackFailed(rolledBack.Reason),
            _ => throw new InvalidOperationException("Unknown publish outcome."),
        };
    }

    /// <summary>Validates and publishes a set of entities as one unit, rolling back on failure.</summary>
    /// <remarks>
    /// Validation is two-phase: everything is read and checked before anything moves, so a refusal leaves the
    /// stores untouched. The archetype moves first, then the instances in the order given. Any failure commits
    /// nothing: the commit session replays its undo steps in reverse.
    /// </remarks>
    /// <param name="userId">Id of the publishing user.</param>
    /// <param name="archetypeId">Id of the archetype to publish, or null to publish only instances.</param>
    /// <param name="instanceIds">Ids of the instances to publish. Duplicates are ignored.</param>
    /// <param name="cancellationToken">Cancels the publish.</param>
    /// <returns>The outcome, before mapping to the caller's result type. Never null.</returns>
    private async ValueTask<PublishCoreOutcome> PublishCoreAsync(
        string userId,
        string? archetypeId,
        IReadOnlyList<string> instanceIds,
        CancellationToken cancellationToken)
    {
        // Validate everything before anything moves. A refusal here leaves the stores untouched.
        Archetype? archetype = null;
        if (archetypeId is not null)
        {
            archetype = await _registry.GetArchetypeStore(userId).ReadAsync(archetypeId, cancellationToken);

            if (archetype is null)
                return new PublishCoreOutcome.Refused(PublishFailureKind.NotFound, [], $"No archetype with id '{archetypeId}' exists in this account.");

            if (archetype.OwnerId is not null && archetype.OwnerId != userId)
                return new PublishCoreOutcome.Refused(PublishFailureKind.NotOwner, [], $"The archetype '{archetype.Name ?? archetypeId}' carries an owner id naming another user.");
        }

        List<Instance> instances = [];
        foreach (string instanceId in instanceIds.Distinct(StringComparer.Ordinal))
        {
            Instance? instance = await _registry.GetInstanceStore(userId).ReadAsync(instanceId, cancellationToken);

            if (instance is null)
                return new PublishCoreOutcome.Refused(PublishFailureKind.NotFound, [], $"No instance with id '{instanceId}' exists in this account.");

            if (instance.OwnerId is not null && instance.OwnerId != userId)
                return new PublishCoreOutcome.Refused(PublishFailureKind.NotOwner, [], $"The instance '{instance.Name ?? instanceId}' carries an owner id naming another user.");

            IReadOnlyList<string> offendingKeys = FindClientPoolRefs(instance.Profile);

            if (offendingKeys.Count > 0)
                return new PublishCoreOutcome.Refused(
                    PublishFailureKind.PoolRefs,
                    offendingKeys,
                    $"The instance '{instance.Name ?? instanceId}' profile references client-scope pool entries: {string.Join(", ", offendingKeys)}. Replace them with server-scope entries before publishing.");

            instances.Add(instance);
        }

        CommitSession session = new();

        try
        {
            Archetype? stampedArchetype = null;
            if (archetype is not null)
            {
                stampedArchetype = StampArchetype(archetype, userId);
                await CommitStampedAsync(
                    _registry.GetArchetypeStore(userId),
                    archetype,
                    stampedArchetype,
                    Path.Combine(_layout.ArchetypesRoot(userId), $"{archetype.Id}.json"),
                    Path.Combine(_layout.SharedArchetypesRoot, $"{archetype.Id}.json"),
                    archetype.Name ?? archetype.Id,
                    session,
                    cancellationToken);
            }

            List<Instance> stampedInstances = [];
            foreach (Instance instance in instances)
            {
                Instance stamped = StampInstance(instance, userId);
                await CommitStampedAsync(
                    _registry.GetInstanceStore(userId),
                    instance,
                    stamped,
                    Path.Combine(_layout.InstancesRoot(userId), $"{instance.Id}.json"),
                    Path.Combine(_layout.SharedInstancesRoot, $"{instance.Id}.json"),
                    instance.Name ?? instance.Id,
                    session,
                    cancellationToken);
                await CommitPolicyFilesAsync(userId, instance.Id, instance.Name ?? instance.Id, session, cancellationToken);
                stampedInstances.Add(stamped);
            }

            if (stampedArchetype is not null)
                _logger.LogInformation("Published archetype {ArchetypeId} for user {UserId}", stampedArchetype.Id, userId);

            foreach (Instance stamped in stampedInstances)
                _logger.LogInformation("Published instance {InstanceId} for user {UserId}", stamped.Id, userId);

            return new PublishCoreOutcome.Published(stampedArchetype, stampedInstances);
        }
        catch (Exception ex)
        {
            IReadOnlyList<string> stuck = await session.RollbackAsync(_logger);

            if (stuck.Count > 0)
            {
                _logger.LogError(ex, "Publish failed and rollback did not complete for {Stuck}", string.Join(", ", stuck));
                return new PublishCoreOutcome.RollbackFailed($"The publish did not complete, and these entities may still be shared: {string.Join(", ", stuck)}. Move them back or archive them from the shared catalog, then try again.");
            }

            _logger.LogError(ex, "Publish failed; everything was rolled back");
            return new PublishCoreOutcome.RolledBack("The publish did not complete, so nothing was shared. Open the server log for the underlying error and try again.");
        }
    }

    /// <summary>Moves an instance's policy files to the shared store, recording an undo step per file moved.</summary>
    /// <remarks>
    /// The instance is already shared when this runs, so the policy files follow it into the shared store.
    /// Each move is recorded separately so a rollback returns exactly the files that moved.
    /// </remarks>
    private async Task CommitPolicyFilesAsync(string userId, string instanceId, string name, CommitSession session, CancellationToken cancellationToken)
    {
        string privateDir = _layout.InstancesRoot(userId);

        foreach (string suffix in InstancePolicyFiles.Suffixes)
        {
            if (!File.Exists(InstancePolicyFiles.PathFor(privateDir, instanceId, suffix)))
                continue;

            await InstancePolicyFiles.MoveOneAsync(privateDir, _layout.SharedInstancesRoot, instanceId, suffix, cancellationToken);
            session.Record($"{name} policy {suffix}", rollbackCt =>
                InstancePolicyFiles.MoveOneAsync(_layout.SharedInstancesRoot, privateDir, instanceId, suffix, rollbackCt));
        }
    }

    /// <summary>Stamps one entity, persists the stamp, and moves the file to the shared store, recording the undo step.</summary>
    private static async Task CommitStampedAsync<T>(
        IEntityStore<T> store,
        T original,
        T stamped,
        string privatePath,
        string sharedPath,
        string name,
        CommitSession session,
        CancellationToken cancellationToken) where T : class, IOwnedEntity
    {
        await store.UpdateAsync(stamped, cancellationToken);

        try
        {
            await FileMover.MoveAsync(privatePath, sharedPath, cancellationToken);
        }
        catch
        {
            // The file never moved, so only the stamp needs undoing.
            session.Record(name, rollbackCt => store.UpdateAsync(original, rollbackCt).AsTask());
            throw;
        }

        session.Record(name, async rollbackCt =>
        {
            await FileMover.MoveAsync(sharedPath, privatePath, rollbackCt);
            await store.UpdateAsync(original, rollbackCt);
        });
    }

    /// <summary>The publish-side stamp for an archetype: the owner id only.</summary>
    private static Archetype StampArchetype(Archetype archetype, string userId) => new(
        archetype.Id,
        archetype.Name,
        archetype.Graph,
        archetype.Layout,
        archetype.ValidationHash,
        archetype.Projections,
        archetype.ControlTriggerBindings,
        archetype.EntryNodeId,
        archetype.Notes,
        userId);

    /// <summary>The publish-side stamp for an instance: owner id and public flag.</summary>
    private static Instance StampInstance(Instance instance, string userId) => new(
        instance.Id,
        instance.Name,
        instance.ArchetypeRef,
        instance.Profile,
        isPublic: true,
        instance.Description,
        instance.Category,
        instance.Tags,
        instance.StreamFolders,
        userId);

    /// <summary>Copies a shared entity into the caller's private store.</summary>
    /// <remarks>
    /// The copy gets a fresh id, a null owner id, and a cleared public flag. The instance's tool and dispatch
    /// policy files are copied under the fresh id as well, so the copy carries its policy. For an instance,
    /// <paramref name="alsoCopyArchetype"/> first copies the referenced archetype under a fresh id and points the
    /// copied instance at the copy; otherwise the copied instance keeps its reference to the shared archetype
    /// unchanged. When the referenced archetype is not in the shared store, the copy is refused as a whole so the
    /// copy never points at a missing or archived archetype.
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

                string copyId = EntityIds.NewId();
                string privateInstancesRoot = _layout.InstancesRoot(userId);

                try
                {
                    // The policy files are copied before the entity exists so a failure here deletes only what it created.
                    await InstancePolicyFiles.CopyAsAsync(_layout.SharedInstancesRoot, id, privateInstancesRoot, copyId, cancellationToken);

                    Instance instanceCopy = new(
                        copyId,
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
                }
                catch (Exception)
                {
                    // Removes policy files copied before a failure; DeleteQuietly ignores files that do not exist.
                    IReadOnlyList<string> leftBehind = InstancePolicyFiles.DeleteQuietly(privateInstancesRoot, copyId);
                    foreach (string path in leftBehind)
                        _logger.LogError("Could not remove the copied policy file {Path} after a failed copy", path);

                    throw;
                }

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

    /// <summary>Why a publish was refused, for mapping to the caller's result type.</summary>
    private enum PublishFailureKind
    {
        NotFound,
        NotOwner,
        PoolRefs,
    }

    /// <summary>The internal result of the shared publish core, mapped to each caller's public result type.</summary>
    private abstract record PublishCoreOutcome
    {
        /// <summary>Everything was validated and committed.</summary>
        public sealed record Published(Archetype? Archetype, IReadOnlyList<Instance> Instances) : PublishCoreOutcome;

        /// <summary>Validation refused the publish before anything moved. Nothing was shared.</summary>
        public sealed record Refused(PublishFailureKind Kind, IReadOnlyList<string> OffendingKeys, string Reason) : PublishCoreOutcome;

        /// <summary>The publish failed partway and everything that had moved was moved back.</summary>
        public sealed record RolledBack(string Reason) : PublishCoreOutcome;

        /// <summary>The publish failed partway and rolling back did not complete; some entities may still be shared.</summary>
        public sealed record RollbackFailed(string Reason) : PublishCoreOutcome;
    }

    /// <summary>Tracks the undo steps of a commit in order, and replays them in reverse on failure.</summary>
    private sealed class CommitSession
    {
        private readonly List<(string Name, Func<CancellationToken, Task> Undo)> _committed = [];

        /// <summary>Records a completed commit step.</summary>
        /// <param name="name">Display name of the entity, for logs and failure reports.</param>
        /// <param name="undo">The action that undoes the step.</param>
        public void Record(string name, Func<CancellationToken, Task> undo)
            => _committed.Add((name, undo));

        /// <summary>Undoes every recorded step in reverse order.</summary>
        /// <remarks>Undo runs uncancelled: a partly shared set is worse than one kept a moment longer.</remarks>
        /// <param name="logger">The logger for rollback failures.</param>
        /// <returns>The names whose undo failed. Empty when everything was rolled back.</returns>
        public async Task<IReadOnlyList<string>> RollbackAsync(ILogger logger)
        {
            List<string> stuck = [];

            for (int i = _committed.Count - 1; i >= 0; i--)
            {
                try
                {
                    await _committed[i].Undo(CancellationToken.None);
                }
                catch (Exception rollbackEx)
                {
                    logger.LogError(rollbackEx, "Rolling back the shared {Name} failed", _committed[i].Name);
                    stuck.Add(_committed[i].Name);
                }
            }

            return stuck;
        }
    }
}
