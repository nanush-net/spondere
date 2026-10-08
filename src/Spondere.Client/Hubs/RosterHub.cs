using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Types;
using Spondere.Client.Services;
using Spondere.Core.Config;
using Spondere.Core.Events;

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
    private readonly ILogger<RosterHub> _logger;

    public RosterHub(
        EntityService entityService,
        RunService runService,
        ConfigService configService,
        PoolService poolService,
        ILogger<RosterHub> logger)
    {
        _entityService = entityService;
        _runService = runService;
        _configService = configService;
        _poolService = poolService;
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
            Task<IReadOnlyList<Instance>> instancesTask = _entityService.ListInstancesAsync(ct);
            Task<IReadOnlyList<EventStream>> streamsTask = _entityService.ListEventStreamsAsync(null, ct);

            await Task.WhenAll(promotedTask, instancesTask, streamsTask);

            return new RosterDto(
                await promotedTask,
                await instancesTask,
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

    public Task<Instance?> GetInstance(string id)
        => _entityService.GetInstanceAsync(id, Context.ConnectionAborted);

    public Task<EventStream> CreateStream(string name, string? instanceRef)
        => _entityService.CreateEventStreamAsync(name, instanceRef, Context.ConnectionAborted);

    public Task<Instance> CreateInstance(string archetypeRef, Profile profile)
        => _entityService.CreateInstanceAsync(archetypeRef, profile, null, Context.ConnectionAborted);

    public Task<Promoted> CreatePromoted(string instanceRef, string displayName)
        => _entityService.CreatePromotedAsync(instanceRef, displayName, null, Context.ConnectionAborted);

    public Task<EventStream?> RenameStream(string streamId, string name)
        => _entityService.RenameEventStreamAsync(streamId, name, Context.ConnectionAborted);

    public Task<bool> DeleteStream(string streamId)
        => _entityService.DeleteEventStreamAsync(streamId, Context.ConnectionAborted);

    // --- Config surface + instance profile (global scope) ---

    public Task<ConfigSurfaceDto> GetConfigSurface(string archetypeId)
        => _configService.GetConfigSurfaceAsync(archetypeId, Context.ConnectionAborted);

    public Task<UpdateProfileResult> UpdateInstanceProfile(string instanceId, Profile profile)
        => _configService.UpdateInstanceProfileAsync(instanceId, profile, Context.ConnectionAborted);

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