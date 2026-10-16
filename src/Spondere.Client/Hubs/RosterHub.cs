using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Client.Services;
using Spondere.Config;
using Spondere.Core.Config;
using Spondere.Core.Events;
using Spondere.Core.Graphs;
using Spondere.Engine.Registries;
using Spondere.Engine.Validation;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for the whole session.</summary>
/// <remarks>
/// The scope is global: roster updates, instance changes, and connection status reach one connection per
/// browser, which lives for the session. The hub is a thin pass-through to the client services and manages no
/// groups of its own.
/// </remarks>
public sealed class RosterHub : Hub
{
    private readonly EntityService _entityService;
    private readonly RunService _runService;
    private readonly ConfigService _configService;
    private readonly PoolService _poolService;
    private readonly CrashDraftService _crashDraftService;
    private readonly NodeRegistry _nodeRegistry;
    private readonly TypeRegistry _typeRegistry;
    private readonly ILogger<RosterHub> _logger;

    public RosterHub(
        EntityService entityService,
        RunService runService,
        ConfigService configService,
        PoolService poolService,
        CrashDraftService crashDraftService,
        NodeRegistry nodeRegistry,
        TypeRegistry typeRegistry,
        ILogger<RosterHub> logger)
    {
        _entityService = entityService;
        _runService = runService;
        _configService = configService;
        _poolService = poolService;
        _crashDraftService = crashDraftService;
        _nodeRegistry = nodeRegistry;
        _typeRegistry = typeRegistry;
        _logger = logger;
    }

    /// <summary>Gets the latest run status per stream.</summary>
    /// <remarks>The browser seeds its status map from this on connect, so a refresh reflects the runs already in flight. The scope is global, so this lives on the roster hub rather than the per-stream hub.</remarks>
    /// <returns>The status per stream id. Empty when no run has reported a status.</returns>
    public Task<IReadOnlyDictionary<string, string>> GetStreamStatuses()
        => Task.FromResult(_runService.GetStreamStatuses());

    /// <summary>Fetches the whole roster in one call.</summary>
    /// <remarks>Cancellation comes from the connection, because SignalR does not inject a token into a client-invoked method.</remarks>
    /// <returns>The promoted entries and the streams. Never null.</returns>
    /// <exception cref="Exception">A store read failed. The failure is logged and rethrown.</exception>
    public async Task<RosterDto> GetRoster()
    {
        try
        {
            CancellationToken ct = Context.ConnectionAborted;

            Task<IReadOnlyList<Promoted>> promotedTask = _entityService.ListPromotedAsync(ct);
            Task<IReadOnlyList<EventStream>> streamsTask = _entityService.ListEventStreamsAsync(null, ct);

            await Task.WhenAll(promotedTask, streamsTask);

            return new RosterDto(
                await promotedTask,
                await streamsTask);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetRoster failed");
            throw;
        }
    }

    /// <summary>Gets an archetype.</summary>
    /// <param name="id">Id of the archetype to read.</param>
    /// <returns>The archetype, or null when it does not exist.</returns>
    public Task<Archetype?> GetArchetype(string id)
        => _entityService.GetArchetypeAsync(id, Context.ConnectionAborted);

    /// <summary>Creates an archetype with an empty graph.</summary>
    /// <remarks>The client process mints the id, and the browser opens the editor with the returned entity's id.</remarks>
    /// <param name="name">The archetype's name.</param>
    /// <returns>The created archetype. Never null.</returns>
    public Task<Archetype> CreateArchetype(string name)
        => _entityService.CreateArchetypeAsync(
            name,
            new ArchetypeGraph([], [], string.Empty),
            new ConfigPageLayout([]),
            Context.ConnectionAborted);

    /// <summary>Saves an archetype from the editor.</summary>
    /// <remarks>
    /// The browser sends the whole entity with a stale validation hash, which the load-time hash check catches.
    /// On success the hub rotates the crash draft into the backup set, so the browser needs no knowledge of
    /// drafts.
    /// </remarks>
    /// <param name="archetype">The archetype to save.</param>
    /// <returns>The saved archetype. Never null.</returns>
    public async Task<Archetype> UpdateArchetype(Archetype archetype)
    {
        Archetype updated = await _entityService.UpdateArchetypeAsync(archetype, Context.ConnectionAborted);
        _crashDraftService.RenameToBackup(archetype.Id);
        return updated;
    }

    /// <summary>Validates a graph in full.</summary>
    /// <remarks>The engine's validator stays internal; the hub maps its outcome onto the wire types. A passing result carries the graph's validation hash.</remarks>
    /// <param name="graph">The graph to validate.</param>
    /// <returns>The validation result, carrying the hash on a pass and the issues on a failure. Never null.</returns>
    public Task<ValidationResultDto> ValidateGraph(ArchetypeGraph graph)
    {
        ValidationOutcome outcome = GraphValidator.Validate(graph.Nodes, graph.Edges, _nodeRegistry);

        if (outcome.Graph is not null)
            return Task.FromResult(new ValidationResultDto(true, outcome.Graph.GraphHash, []));

        IReadOnlyList<ValidationIssueDto> issues = outcome.Report!.Issues
            .Select(ToValidationIssueDto)
            .ToList();
        return Task.FromResult(new ValidationResultDto(false, string.Empty, issues));
    }

    /// <summary>Runs one validation check against a graph.</summary>
    /// <remarks>The browser calls this in real time while the graph is edited.</remarks>
    /// <param name="checkName">Name of the check to run.</param>
    /// <param name="graph">The graph to check.</param>
    /// <returns>The first issue the check found, or null when the graph passes it.</returns>
    /// <exception cref="ArgumentException"><paramref name="checkName"/> names no check.</exception>
    public Task<ValidationIssueDto?> RunCheck(string checkName, ArchetypeGraph graph)
    {
        ValidationIssue? issue = GraphValidator.RunCheck(checkName, graph.Nodes, graph.Edges, _nodeRegistry);
        return Task.FromResult(issue is null ? null : ToValidationIssueDto(issue));
    }

    private static ValidationIssueDto ToValidationIssueDto(ValidationIssue issue) =>
        new(issue.Check, issue.Key, issue.Problem, issue.Resolution);

    /// <summary>Saves a crash draft for an archetype.</summary>
    /// <remarks>The scope is global; the draft belongs to the archetype, not to a stream.</remarks>
    /// <param name="draft">The draft to save.</param>
    /// <returns>A task that completes when the draft is saved.</returns>
    public Task SaveCrashDraft(DraftPayloadDto draft)
        => _crashDraftService.SaveDraftAsync(
            new CrashDraft(
                draft.ArchetypeId,
                draft.Name,
                draft.Graph,
                draft.Layout,
                draft.LastValidatedHash,
                DateTime.UtcNow),
            Context.ConnectionAborted);

    /// <summary>Loads an archetype's crash draft.</summary>
    /// <param name="archetypeId">Id of the archetype.</param>
    /// <returns>The draft's payload, or null when the archetype has no draft.</returns>
    public async Task<DraftPayloadDto?> LoadCrashDraft(string archetypeId)
    {
        CrashDraft? draft = await _crashDraftService.LoadDraftAsync(archetypeId, Context.ConnectionAborted);
        return draft is null
            ? null
            : new DraftPayloadDto(draft.ArchetypeId, draft.Name, draft.Graph, draft.Layout, draft.LastValidatedHash);
    }

    /// <summary>Lists the saved crash drafts.</summary>
    /// <returns>One entry per draft. Empty when none exist. Never null.</returns>
    public async Task<IReadOnlyList<DraftEntryDto>> ListCrashDrafts()
    {
        IReadOnlyList<CrashDraft> drafts = await _crashDraftService.ListDraftsAsync(Context.ConnectionAborted);
        return drafts
            .Select(d => new DraftEntryDto(d.ArchetypeId, d.Name, d.SavedAt))
            .ToList();
    }

    /// <summary>Deletes an archetype's crash draft.</summary>
    /// <param name="archetypeId">Id of the archetype.</param>
    /// <returns>True when a draft was deleted; false when the archetype had none.</returns>
    public Task<bool> DeleteCrashDraft(string archetypeId)
        => Task.FromResult(_crashDraftService.DeleteDraft(archetypeId));

    /// <summary>Gets every registered node type's descriptor.</summary>
    /// <remarks>Feeds the canvas palette and drag-time connection validation.</remarks>
    /// <returns>The descriptors. Empty when no node is registered. Never null.</returns>
    public Task<NodeDescriptorListDto> GetNodeDescriptors()
    {
        IReadOnlyList<NodeDescriptorDto> descriptors = _nodeRegistry
            .GetAllWithTypeNames()
            .Select(d => new NodeDescriptorDto(
                d.NodeType,
                d.Descriptor.Category,
                d.Descriptor.Description,
                d.Descriptor.InputPorts.Select(ToPortDto).ToList(),
                d.Descriptor.OutputPorts.Select(ToPortDto).ToList()))
            .ToList();

        return Task.FromResult(new NodeDescriptorListDto(descriptors));
    }

    /// <summary>Maps a port descriptor onto its wire type.</summary>
    /// <remarks>Enum values become strings, so the browser reads them directly. The type definition is resolved from the registry and is null when the port's type is not registered.</remarks>
    /// <param name="p">The descriptor to map.</param>
    /// <returns>The wire type. Never null.</returns>
    private PortDescriptorDto ToPortDto(PortDescriptor p)
    {
        TypeDefinitionDto? typeDefinition = null;
        if (_typeRegistry.HasDefinition(p.TypeName))
        {
            TypeDefinition definition = _typeRegistry.ResolveDefinition(p.TypeName);
            typeDefinition = new TypeDefinitionDto(
                definition.Surfacing.ToString(),
                definition.SupportsPool,
                definition.SupportsFreeForm,
                definition.PoolName,
                definition.Widget?.ToString());
        }

        return new PortDescriptorDto(
            p.Name,
            p.TypeName,
            p.Direction.ToString(),
            p.Convergence.ToString(),
            p.Required,
            typeDefinition);
    }

    /// <summary>Gets an instance.</summary>
    /// <param name="id">Id of the instance to read.</param>
    /// <returns>The instance, or null when it does not exist.</returns>
    public Task<Instance?> GetInstance(string id)
        => _entityService.GetInstanceAsync(id, Context.ConnectionAborted);

    /// <summary>Lists every instance.</summary>
    /// <returns>The instances. Empty when none exist. Never null.</returns>
    public Task<IReadOnlyList<Instance>> ListInstances()
        => _entityService.ListInstancesAsync(Context.ConnectionAborted);

    /// <summary>Lists every archetype.</summary>
    /// <returns>The archetypes. Empty when none exist. Never null.</returns>
    public Task<IReadOnlyList<Archetype>> ListArchetypes()
        => _entityService.ListArchetypesAsync(Context.ConnectionAborted);

    /// <summary>Creates a stream.</summary>
    /// <param name="name">The stream's display name.</param>
    /// <param name="instanceRef">The instance the stream relates to, or null.</param>
    /// <returns>The created stream. Never null.</returns>
    public Task<EventStream> CreateStream(string name, string? instanceRef)
        => _entityService.CreateEventStreamAsync(name, instanceRef, Context.ConnectionAborted);

    /// <summary>Creates an instance from an archetype and a profile.</summary>
    /// <param name="archetypeRef">Id of the archetype to build from.</param>
    /// <param name="profile">The profile holding the instance's config values.</param>
    /// <param name="name">The instance's name, or null.</param>
    /// <returns>The created instance. Never null.</returns>
    public Task<Instance> CreateInstance(string archetypeRef, Profile profile, string? name)
        => _entityService.CreateInstanceAsync(name, archetypeRef, profile, null, Context.ConnectionAborted);

    /// <summary>Renames an instance.</summary>
    /// <param name="instanceId">Id of the instance to rename.</param>
    /// <param name="name">The new name.</param>
    /// <returns>The renamed instance, or null when it does not exist.</returns>
    public Task<Instance?> RenameInstance(string instanceId, string name)
        => _entityService.RenameInstanceAsync(instanceId, name, Context.ConnectionAborted);

    /// <summary>Adds an instance to the current user's roster.</summary>
    /// <param name="instanceRef">Id of the instance to add.</param>
    /// <returns>The created promotion record. Never null.</returns>
    public Task<Promoted> CreatePromoted(string instanceRef)
        => _entityService.CreatePromotedAsync(instanceRef, Context.ConnectionAborted);

    /// <summary>Removes an instance from the current user's roster.</summary>
    /// <param name="promotedId">Id of the promotion record to remove.</param>
    /// <returns>True when the record was deleted; false when it did not exist.</returns>
    public Task<bool> DeletePromoted(string promotedId)
        => _entityService.DeletePromotedAsync(promotedId, Context.ConnectionAborted);

    /// <summary>Archives an instance.</summary>
    /// <remarks>Its streams and promotion records are removed too, with the tapes preserved. Each deletion reports its own event, so the roster and catalog update without a refetch.</remarks>
    /// <param name="instanceId">Id of the instance to archive.</param>
    /// <returns>True when the instance was deleted; false when it did not exist.</returns>
    public Task<bool> DeleteInstance(string instanceId)
        => _entityService.DeleteInstanceAsync(instanceId, Context.ConnectionAborted);

    /// <summary>Renames a stream.</summary>
    /// <param name="streamId">Id of the stream to rename.</param>
    /// <param name="name">The new display name.</param>
    /// <returns>The renamed stream, or null when it does not exist.</returns>
    public Task<EventStream?> RenameStream(string streamId, string name)
        => _entityService.RenameEventStreamAsync(streamId, name, Context.ConnectionAborted);

    /// <summary>Deletes a stream's metadata entity.</summary>
    /// <param name="streamId">Id of the stream to delete.</param>
    /// <returns>True when the entity was deleted; false when it did not exist.</returns>
    public Task<bool> DeleteStream(string streamId)
        => _entityService.DeleteEventStreamAsync(streamId, Context.ConnectionAborted);

    /// <summary>Gets an archetype's config surface.</summary>
    /// <param name="archetypeId">Id of the archetype.</param>
    /// <returns>The config surface, carrying the extracted inputs and any issue. Never null.</returns>
    public Task<ConfigSurfaceDto> GetConfigSurface(string archetypeId)
        => _configService.GetConfigSurfaceAsync(archetypeId, Context.ConnectionAborted);

    /// <summary>Updates an instance's profile.</summary>
    /// <param name="instanceId">Id of the instance.</param>
    /// <param name="profile">The profile to save.</param>
    /// <returns>The update result, carrying the instance and any issue. Never null.</returns>
    public Task<UpdateProfileResult> UpdateInstanceProfile(string instanceId, Profile profile)
        => _configService.UpdateInstanceProfileAsync(instanceId, profile, Context.ConnectionAborted);

    /// <summary>Validates an instance's stored profile.</summary>
    /// <remarks>Read-only, so the catalog can flag profile issues without saving.</remarks>
    /// <param name="instanceId">Id of the instance.</param>
    /// <returns>The issues found. Empty when the profile is valid. Never null.</returns>
    public Task<IReadOnlyList<ConfigIssueDto>> ValidateInstanceProfile(string instanceId)
        => _configService.ValidateInstanceProfileAsync(instanceId, Context.ConnectionAborted);

    /// <summary>Gets a pool's entries.</summary>
    /// <param name="poolName">Name of the pool.</param>
    /// <returns>The pool's entries. Empty when the pool holds none. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntryDto>> GetPoolEntries(string poolName)
    {
        IReadOnlyList<PoolEntry> entries = await _poolService.GetPoolEntriesAsync(poolName, Context.ConnectionAborted);
        return entries.Select(ToPoolEntryDto).ToList();
    }

    /// <summary>Adds an entry to a pool.</summary>
    /// <param name="poolName">Name of the pool.</param>
    /// <param name="entry">The entry to add.</param>
    /// <returns>The pool's entries after the addition. Never null.</returns>
    /// <exception cref="InvalidOperationException">The pool already holds an entry with the id.</exception>
    public async Task<IReadOnlyList<PoolEntryDto>> AddPoolEntry(string poolName, PoolEntryDto entry)
    {
        PoolEntry poolEntry = new() { Id = entry.Id, Properties = entry.Properties };
        IReadOnlyList<PoolEntry> entries = await _poolService.AddPoolEntryAsync(poolName, poolEntry, Context.ConnectionAborted);
        return entries.Select(ToPoolEntryDto).ToList();
    }

    /// <summary>Updates an entry in a pool.</summary>
    /// <param name="poolName">Name of the pool.</param>
    /// <param name="originalId">The entry's current id.</param>
    /// <param name="entry">The entry to store.</param>
    /// <returns>The pool's entries after the update. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntryDto>> UpdatePoolEntry(string poolName, string originalId, PoolEntryDto entry)
    {
        PoolEntry poolEntry = new() { Id = entry.Id, Properties = entry.Properties };
        IReadOnlyList<PoolEntry> entries = await _poolService.UpdatePoolEntryAsync(poolName, originalId, poolEntry, Context.ConnectionAborted);
        return entries.Select(ToPoolEntryDto).ToList();
    }

    /// <summary>Removes an entry from a pool.</summary>
    /// <param name="poolName">Name of the pool.</param>
    /// <param name="entryId">Id of the entry to remove.</param>
    /// <returns>The pool's entries after the removal. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntryDto>> RemovePoolEntry(string poolName, string entryId)
    {
        IReadOnlyList<PoolEntry> entries = await _poolService.RemovePoolEntryAsync(poolName, entryId, Context.ConnectionAborted);
        return entries.Select(ToPoolEntryDto).ToList();
    }

    private static PoolEntryDto ToPoolEntryDto(PoolEntry entry) => new(entry.Id, entry.Properties);
}
