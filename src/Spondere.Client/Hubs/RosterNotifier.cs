using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Services;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Events;

namespace Spondere.Client.Hubs;

/// <summary>Bridges entity changes to every connected browser.</summary>
/// <remarks>
/// Subscribes to the entity service's events once and broadcasts to all roster clients, which keeps the entity
/// service free of SignalR dependencies. The scope is global: roster updates and instance changes reach every
/// connected browser.
/// </remarks>
internal sealed class RosterNotifier
{
    private readonly IHubContext<GlobalHub> _hubContext;
    private readonly EntityService _entityService;
    private readonly RunService _runService;
    private readonly ILogger<RosterNotifier> _logger;

    public RosterNotifier(
        IHubContext<GlobalHub> hubContext,
        EntityService entityService,
        RunService runService,
        ILogger<RosterNotifier> logger)
    {
        _hubContext = hubContext;
        _entityService = entityService;
        _runService = runService;
        _logger = logger;
    }

    /// <summary>Wires the entity event subscriptions.</summary>
    /// <remarks>Called once at startup.</remarks>
    internal void Start()
    {
        _entityService.OnEntityCreated += OnEntityCreated;
        _entityService.OnArchetypeUpdated += OnArchetypeUpdated;
        _entityService.OnInstanceUpdated += OnInstanceUpdated;
        _entityService.OnEventStreamDeleted += OnEventStreamDeleted;
        _entityService.OnEventStreamRenamed += OnEventStreamRenamed;
        _entityService.OnPromotedDeleted += OnPromotedDeleted;
        _entityService.OnInstanceDeleted += OnInstanceDeleted;
        _entityService.OnArchetypeDeleted += OnArchetypeDeleted;
        _runService.RuntimeStateChanged += OnRuntimeStateChanged;
        _logger.LogInformation("Roster notifier started");
    }

    /// <summary>Broadcasts a created entity to every browser.</summary>
    /// <remarks>Sends the entity type name alongside the entity, so the browser merges it into the right roster list without refetching.</remarks>
    /// <param name="entity">The created entity.</param>
    private void OnEntityCreated(ISpondereEntity entity)
    {
        string entityTypeName = entity.GetType().Name;

        _ = _hubContext.Clients
            .All
            .SendAsync("RosterUpdated", entityTypeName, entity, CancellationToken.None);

        _logger.LogDebug("Pushed roster update for {EntityType}", entityTypeName);
    }

    /// <summary>Broadcasts an archetype save to every browser.</summary>
    /// <remarks>Sends the archetype id, so the browser invalidates that archetype's cache entry and the catalog list.</remarks>
    /// <param name="archetype">The saved archetype.</param>
    private void OnArchetypeUpdated(Archetype archetype)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("ArchetypeUpdated", archetype.Id, CancellationToken.None);

        _logger.LogDebug("Pushed archetype update for {ArchetypeId}", archetype.Id);
    }

    /// <summary>Broadcasts an instance update to every browser.</summary>
    /// <remarks>Sends the instance id, so the browser invalidates that instance's cache entry and the catalog list.</remarks>
    /// <param name="instance">The updated instance.</param>
    private void OnInstanceUpdated(Instance instance)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("InstanceUpdated", instance.Id, CancellationToken.None);

        _logger.LogDebug("Pushed instance update for {InstanceId}", instance.Id);
    }

    /// <summary>Broadcasts a runtime lifecycle change to every browser.</summary>
    /// <remarks>
    /// Sends the stream id and whether a runtime now exists, so every roster and catalog row updates its indicator
    /// without a refetch. The scope is global: the indicator shows for streams whose viewport is not open.
    /// </remarks>
    /// <param name="streamId">Id of the stream whose runtime changed.</param>
    /// <param name="exists">Whether the stream now has a runtime.</param>
    private void OnRuntimeStateChanged(string streamId, bool exists)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("RuntimeStateChanged", streamId, exists, CancellationToken.None);

        _logger.LogDebug("Pushed runtime state {Exists} for {StreamId}", exists, streamId);
    }

    /// <summary>Broadcasts a stream deletion to every browser.</summary>
    /// <remarks>Sends the stream id, so the browser removes it from the roster cache.</remarks>
    /// <param name="streamId">Id of the deleted stream.</param>
    private void OnEventStreamDeleted(string streamId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("StreamDeleted", streamId, CancellationToken.None);

        _logger.LogDebug("Pushed stream deletion for {StreamId}", streamId);
    }

    /// <summary>Broadcasts a stream rename to every browser.</summary>
    /// <remarks>Sends the renamed entity, so the browser replaces that single roster entry by id.</remarks>
    /// <param name="eventStream">The renamed stream.</param>
    private void OnEventStreamRenamed(EventStream eventStream)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("StreamRenamed", eventStream, CancellationToken.None);

        _logger.LogDebug("Pushed stream rename for {StreamId}", eventStream.Id);
    }

    /// <summary>Broadcasts an un-promote to every browser.</summary>
    /// <remarks>Sends the promotion record's id, so the browser removes that roster entry.</remarks>
    /// <param name="promotedId">Id of the removed promotion record.</param>
    private void OnPromotedDeleted(string promotedId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("PromotedDeleted", promotedId, CancellationToken.None);

        _logger.LogDebug("Pushed un-promote for {PromotedId}", promotedId);
    }

    /// <summary>Broadcasts an instance archive to every browser.</summary>
    /// <remarks>Sends the instance id, so the browser drops it from the catalog cache. Its streams and promotion records are pushed by their own deletions.</remarks>
    /// <param name="instanceId">Id of the archived instance.</param>
    private void OnInstanceDeleted(string instanceId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("InstanceDeleted", instanceId, CancellationToken.None);

        _logger.LogDebug("Pushed instance deletion for {InstanceId}", instanceId);
    }

    /// <summary>Broadcasts an archetype deletion to every browser.</summary>
    /// <remarks>Sends the archetype id, so the browser drops it from the catalog cache and closes its editor tab.</remarks>
    /// <param name="archetypeId">Id of the deleted archetype.</param>
    private void OnArchetypeDeleted(string archetypeId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("ArchetypeDeleted", archetypeId, CancellationToken.None);

        _logger.LogDebug("Pushed archetype deletion for {ArchetypeId}", archetypeId);
    }
}
