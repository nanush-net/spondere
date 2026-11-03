using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Services;
using Spondere.Client.Services.Entities;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Events;

namespace Spondere.Client.Hubs;

/// <summary>Bridges entity changes to every connected browser.</summary>
internal sealed class EntityNotifier
{
    private readonly IHubContext<EntityHub> _hubContext;
    private readonly EntityService _entityService;
    private readonly ILogger<EntityNotifier> _logger;

    public EntityNotifier(
        IHubContext<EntityHub> hubContext,
        EntityService entityService,
        ILogger<EntityNotifier> logger)
    {
        _hubContext = hubContext;
        _entityService = entityService;
        _logger = logger;
    }

    /// <summary>Wires the entity event subscriptions.</summary>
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
        _logger.LogInformation("Entity notifier started");
    }

    /// <summary>Broadcasts a created entity to every browser.</summary>
    private void OnEntityCreated(ISpondereEntity entity)
    {
        string entityTypeName = entity.GetType().Name;

        _ = _hubContext.Clients
            .All
            .SendAsync("RosterUpdated", entityTypeName, entity, CancellationToken.None);

        _logger.LogDebug("Pushed roster update for {EntityType}", entityTypeName);
    }

    /// <summary>Broadcasts an archetype save to every browser.</summary>
    private void OnArchetypeUpdated(Archetype archetype)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("ArchetypeUpdated", archetype.Id, CancellationToken.None);

        _logger.LogDebug("Pushed archetype update for {ArchetypeId}", archetype.Id);
    }

    /// <summary>Broadcasts an instance update to every browser.</summary>
    private void OnInstanceUpdated(Instance instance)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("InstanceUpdated", instance.Id, CancellationToken.None);

        _logger.LogDebug("Pushed instance update for {InstanceId}", instance.Id);
    }

    /// <summary>Broadcasts a stream deletion to every browser.</summary>
    private void OnEventStreamDeleted(string streamId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("StreamDeleted", streamId, CancellationToken.None);

        _logger.LogDebug("Pushed stream deletion for {StreamId}", streamId);
    }

    /// <summary>Broadcasts a stream rename to every browser.</summary>
    private void OnEventStreamRenamed(EventStream eventStream)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("StreamRenamed", eventStream, CancellationToken.None);

        _logger.LogDebug("Pushed stream rename for {StreamId}", eventStream.Id);
    }

    /// <summary>Broadcasts an un-promote to every browser.</summary>
    private void OnPromotedDeleted(string promotedId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("PromotedDeleted", promotedId, CancellationToken.None);

        _logger.LogDebug("Pushed un-promote for {PromotedId}", promotedId);
    }

    /// <summary>Broadcasts an instance archive to every browser.</summary>
    private void OnInstanceDeleted(string instanceId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("InstanceDeleted", instanceId, CancellationToken.None);

        _logger.LogDebug("Pushed instance deletion for {InstanceId}", instanceId);
    }

    /// <summary>Broadcasts an archetype deletion to every browser.</summary>
    private void OnArchetypeDeleted(string archetypeId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("ArchetypeDeleted", archetypeId, CancellationToken.None);

        _logger.LogDebug("Pushed archetype deletion for {ArchetypeId}", archetypeId);
    }
}
