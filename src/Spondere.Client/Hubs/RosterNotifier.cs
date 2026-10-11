using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Services;
using Spondere.Core.Config;
using Spondere.Core.Events;

namespace Spondere.Client.Hubs;

// Singleton bridge: subscribes to EntityService.OnEntityCreated once,
// broadcasts RosterUpdated to all RosterHub clients. Keeps EntityService
// free of SignalR dependencies. Same pattern as StreamNotifier.
// (D-UI-045: global scope - roster updates, instance changes.)
internal sealed class RosterNotifier
{
    private readonly IHubContext<RosterHub> _hubContext;
    private readonly EntityService _entityService;
    private readonly ILogger<RosterNotifier> _logger;

    public RosterNotifier(
        IHubContext<RosterHub> hubContext,
        EntityService entityService,
        ILogger<RosterNotifier> logger)
    {
        _hubContext = hubContext;
        _entityService = entityService;
        _logger = logger;
    }

    // Called once on app startup. Wires the entity event subscriptions.
    internal void Start()
    {
        _entityService.OnEntityCreated += OnEntityCreated;
        _entityService.OnArchetypeUpdated += OnArchetypeUpdated;
        _entityService.OnInstanceUpdated += OnInstanceUpdated;
        _entityService.OnEventStreamDeleted += OnEventStreamDeleted;
        _entityService.OnEventStreamRenamed += OnEventStreamRenamed;
        _entityService.OnPromotedDeleted += OnPromotedDeleted;
        _entityService.OnInstanceDeleted += OnInstanceDeleted;
        _logger.LogInformation("Roster notifier started");
    }

    // Broadcasts to all connected browsers. Sends the entity type name
    // alongside the entity so the browser can merge into the correct
    // roster array. The browser does a targeted setQueryData append - no full roster refetch.
    private void OnEntityCreated(ISpondereEntity entity)
    {
        string entityTypeName = entity.GetType().Name;

        _ = _hubContext.Clients
            .All
            .SendAsync("RosterUpdated", entityTypeName, entity, CancellationToken.None);

        _logger.LogDebug("Pushed roster update for {EntityType}", entityTypeName);
    }

    // Broadcasts an archetype save to all connected browsers. Sends the
    // archetype ID so the browser invalidates that archetype's cache entry and
    // the catalog list.
    private void OnArchetypeUpdated(Archetype archetype)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("ArchetypeUpdated", archetype.Id, CancellationToken.None);

        _logger.LogDebug("Pushed archetype update for {ArchetypeId}", archetype.Id);
    }

    // Broadcasts an instance update to all connected browsers. Sends the
    // instance ID so the browser invalidates that instance's cache entry and
    // the catalog list - a rename (or any instance edit) then reads fresh.
    private void OnInstanceUpdated(Instance instance)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("InstanceUpdated", instance.Id, CancellationToken.None);

        _logger.LogDebug("Pushed instance update for {InstanceId}", instance.Id);
    }

    // Broadcasts stream deletion to all connected browsers. Sends the stream
    // ID so the browser can remove it from the roster cache.
    private void OnEventStreamDeleted(string streamId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("StreamDeleted", streamId, CancellationToken.None);

        _logger.LogDebug("Pushed stream deletion for {StreamId}", streamId);
    }

    // Broadcasts a stream rename to all connected browsers. Sends the renamed
    // entity so the browser replaces that single roster entry by id.
    private void OnEventStreamRenamed(EventStream eventStream)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("StreamRenamed", eventStream, CancellationToken.None);

        _logger.LogDebug("Pushed stream rename for {StreamId}", eventStream.Id);
    }

    // Broadcasts an un-promote to all connected browsers. Sends the promoted ID
    // so the browser removes that roster entry.
    private void OnPromotedDeleted(string promotedId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("PromotedDeleted", promotedId, CancellationToken.None);

        _logger.LogDebug("Pushed un-promote for {PromotedId}", promotedId);
    }

    // Broadcasts an instance archive to all connected browsers. Sends the
    // instance ID so the browser drops it from the catalog cache. Its streams
    // and promoted entries are pushed separately by their own deletes.
    private void OnInstanceDeleted(string instanceId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("InstanceDeleted", instanceId, CancellationToken.None);

        _logger.LogDebug("Pushed instance deletion for {InstanceId}", instanceId);
    }
}
