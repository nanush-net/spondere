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

// Global scope hub. One connection per browser, lives for the session.
// Thin pass-through to EntityService. No group management.
// (D-UI-045: global scope - roster updates, instance changes, connection status.)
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

    // Latest run status per stream. The browser seeds its status map from this
    // on connect so a refresh reflects runs already in flight. Global scope
    // (D-UI-045) - same hub as the roster, not the per-stream hub.
    public Task<IReadOnlyDictionary<string, string>> GetStreamStatuses()
        => Task.FromResult(_runService.GetStreamStatuses());

    // Fetch all roster data in one call. Browser caches under ['roster'].
    // CancellationToken comes from Context.ConnectionAborted - SignalR does
    // not auto-inject it for client-invoked methods.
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

    public Task<Archetype?> GetArchetype(string id)
        => _entityService.GetArchetypeAsync(id, Context.ConnectionAborted);

    // Create a new archetype (empty graph, default name). The client process
    // mints the ID (D-UI-028); the browser opens the editor with the returned
    // entity's real ID.
    public Task<Archetype> CreateArchetype(string name)
        => _entityService.CreateArchetypeAsync(
            name,
            new ArchetypeGraph([], [], string.Empty),
            new ConfigPageLayout([]),
            Context.ConnectionAborted);

    // Save an archetype from the editor. The browser sends the full entity with
    // a stale validation hash (empty by design, D-GE-030); the load-time hash
    // check catches it. The client process persists and fires OnArchetypeUpdated.
    // The hub is the composition point: on success it rotates the crash draft
    // into the backup set (D-UI-024) - the browser knows nothing about drafts.
    public async Task<Archetype> UpdateArchetype(Archetype archetype)
    {
        Archetype updated = await _entityService.UpdateArchetypeAsync(archetype, Context.ConnectionAborted);
        _crashDraftService.RenameToBackup(archetype.Id);
        return updated;
    }

    // Full graph validation (D-GE-020). GraphValidator stays internal to Engine;
    // the DTOs map at this boundary. A pass carries the validation hash (D-GE-021).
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

    // One individual check in real time during editing (D-GE-029). Returns the
    // first issue the check finds, or null when the graph passes it.
    public Task<ValidationIssueDto?> RunCheck(string checkName, ArchetypeGraph graph)
    {
        ValidationIssue? issue = GraphValidator.RunCheck(checkName, graph.Nodes, graph.Edges, _nodeRegistry);
        return Task.FromResult(issue is null ? null : ToValidationIssueDto(issue));
    }

    private static ValidationIssueDto ToValidationIssueDto(ValidationIssue issue) =>
        new(issue.Check, issue.Key, issue.Problem, issue.Resolution);

    // --- Crash draft (global scope, D-UI-024) ---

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

    public async Task<DraftPayloadDto?> LoadCrashDraft(string archetypeId)
    {
        CrashDraft? draft = await _crashDraftService.LoadDraftAsync(archetypeId, Context.ConnectionAborted);
        return draft is null
            ? null
            : new DraftPayloadDto(draft.ArchetypeId, draft.Name, draft.Graph, draft.Layout, draft.LastValidatedHash);
    }

    public async Task<IReadOnlyList<DraftEntryDto>> ListCrashDrafts()
    {
        IReadOnlyList<CrashDraft> drafts = await _crashDraftService.ListDraftsAsync(Context.ConnectionAborted);
        return drafts
            .Select(d => new DraftEntryDto(d.ArchetypeId, d.Name, d.SavedAt))
            .ToList();
    }

    public Task<bool> DeleteCrashDraft(string archetypeId)
        => Task.FromResult(_crashDraftService.DeleteDraft(archetypeId));

    // All registered node descriptors, for the canvas palette and drag-time
    // connection validation. NodeRegistry is internal to Engine; Client has
    // InternalsVisibleTo. The registry is already in DI as a singleton.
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

    // Maps PortDescriptor -> PortDescriptorDto. Enum values become strings so
    // the browser sees "Input"/"Output" and "And"/"Or" directly. TypeDefinition
    // is resolved from the registry; null when the port's type is not registered.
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

    public Task<Instance?> GetInstance(string id)
        => _entityService.GetInstanceAsync(id, Context.ConnectionAborted);

    // --- Catalog (global scope) - independent of the roster fetch ---

    public Task<IReadOnlyList<Instance>> ListInstances()
        => _entityService.ListInstancesAsync(Context.ConnectionAborted);

    public Task<IReadOnlyList<Archetype>> ListArchetypes()
        => _entityService.ListArchetypesAsync(Context.ConnectionAborted);

    public Task<EventStream> CreateStream(string name, string? instanceRef)
        => _entityService.CreateEventStreamAsync(name, instanceRef, Context.ConnectionAborted);

    public Task<Instance> CreateInstance(string archetypeRef, Profile profile, string? name)
        => _entityService.CreateInstanceAsync(name, archetypeRef, profile, null, Context.ConnectionAborted);

    public Task<Instance?> RenameInstance(string instanceId, string name)
        => _entityService.RenameInstanceAsync(instanceId, name, Context.ConnectionAborted);

    public Task<Promoted> CreatePromoted(string instanceRef)
        => _entityService.CreatePromotedAsync(instanceRef, Context.ConnectionAborted);

    public Task<bool> DeletePromoted(string promotedId)
        => _entityService.DeletePromotedAsync(promotedId, Context.ConnectionAborted);

    // Archive an instance: its streams (tapes preserved) and promoted entries
    // are removed too, then the instance itself. Each delete pushes its own
    // event, so the roster and catalog update without a full refetch.
    public Task<bool> DeleteInstance(string instanceId)
        => _entityService.DeleteInstanceAsync(instanceId, Context.ConnectionAborted);

    public Task<EventStream?> RenameStream(string streamId, string name)
        => _entityService.RenameEventStreamAsync(streamId, name, Context.ConnectionAborted);

    public Task<bool> DeleteStream(string streamId)
        => _entityService.DeleteEventStreamAsync(streamId, Context.ConnectionAborted);

    // --- Config surface + instance profile (global scope) ---

    public Task<ConfigSurfaceDto> GetConfigSurface(string archetypeId)
        => _configService.GetConfigSurfaceAsync(archetypeId, Context.ConnectionAborted);

    public Task<UpdateProfileResult> UpdateInstanceProfile(string instanceId, Profile profile)
        => _configService.UpdateInstanceProfileAsync(instanceId, profile, Context.ConnectionAborted);

    // Read-only structural validation of an instance's stored profile. Used by
    // the catalog to flag profile issues (e.g. an unconfigured model) without
    // saving. No write path.
    public Task<IReadOnlyList<ConfigIssueDto>> ValidateInstanceProfile(string instanceId)
        => _configService.ValidateInstanceProfileAsync(instanceId, Context.ConnectionAborted);

    // --- Local pool management (global scope) ---

    public async Task<IReadOnlyList<PoolEntryDto>> GetPoolEntries(string poolName)
    {
        IReadOnlyList<PoolEntry> entries = await _poolService.GetPoolEntriesAsync(poolName, Context.ConnectionAborted);
        return entries.Select(ToPoolEntryDto).ToList();
    }

    public async Task<IReadOnlyList<PoolEntryDto>> AddPoolEntry(string poolName, PoolEntryDto entry)
    {
        PoolEntry poolEntry = new() { Id = entry.Id, Properties = entry.Properties };
        IReadOnlyList<PoolEntry> entries = await _poolService.AddPoolEntryAsync(poolName, poolEntry, Context.ConnectionAborted);
        return entries.Select(ToPoolEntryDto).ToList();
    }

    public async Task<IReadOnlyList<PoolEntryDto>> UpdatePoolEntry(string poolName, string originalId, PoolEntryDto entry)
    {
        PoolEntry poolEntry = new() { Id = entry.Id, Properties = entry.Properties };
        IReadOnlyList<PoolEntry> entries = await _poolService.UpdatePoolEntryAsync(poolName, originalId, poolEntry, Context.ConnectionAborted);
        return entries.Select(ToPoolEntryDto).ToList();
    }

    public async Task<IReadOnlyList<PoolEntryDto>> RemovePoolEntry(string poolName, string entryId)
    {
        IReadOnlyList<PoolEntry> entries = await _poolService.RemovePoolEntryAsync(poolName, entryId, Context.ConnectionAborted);
        return entries.Select(ToPoolEntryDto).ToList();
    }

    private static PoolEntryDto ToPoolEntryDto(PoolEntry entry) => new(entry.Id, entry.Properties);
}