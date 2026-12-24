using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Events;
using Spondere.Client.Server;
using Spondere.Client.Services;
using Spondere.Client.Services.Bootstrap;
using Spondere.Client.Services.Entities;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Events;

namespace Spondere.Client.Hubs;

/// <summary>Bridges entity changes to every connected browser.</summary>
internal sealed class EntityNotifier
{
    /// <summary>The time between coalesced activity flushes.</summary>
    private static readonly TimeSpan ActivityFlushInterval = TimeSpan.FromSeconds(1);

    private readonly IHubContext<EntityHub> _hubContext;
    private readonly EntityService _entityService;
    private readonly RemoteEventStreamStore _eventStreamStore;
    private readonly ILogger<EntityNotifier> _logger;

    /// <summary>The last event timestamp buffered per stream, waiting for the next flush.</summary>
    /// <remarks>Keyed by stream id, so one stream's append never overwrites another's pending time.</remarks>
    private readonly ConcurrentDictionary<string, DateTimeOffset> _pendingActivity = new();

    private readonly PeriodicTimer _activityTimer = new(ActivityFlushInterval);

    public EntityNotifier(
        IHubContext<EntityHub> hubContext,
        EntityService entityService,
        RemoteEventStreamStore eventStreamStore,
        ILogger<EntityNotifier> logger)
    {
        _hubContext = hubContext;
        _entityService = entityService;
        _eventStreamStore = eventStreamStore;
        _logger = logger;
    }

    /// <summary>Wires the entity and activity subscriptions and starts the activity flush loop.</summary>
    /// <remarks>Called once at startup. The flush loop runs until the process exits.</remarks>
    internal void Start()
    {
        _entityService.OnEntityCreated += OnEntityCreated;
        _entityService.OnArchetypeUpdated += OnArchetypeUpdated;
        _entityService.OnInstanceUpdated += OnInstanceUpdated;
        _entityService.OnEventStreamDeleted += OnEventStreamDeleted;
        _entityService.OnEventStreamRenamed += OnEventStreamRenamed;
        _entityService.OnEventStreamFolderChanged += OnEventStreamFolderChanged;
        _entityService.OnEventStreamUnreadChanged += OnEventStreamUnreadChanged;
        _entityService.OnPromotedDeleted += OnPromotedDeleted;
        _entityService.OnInstanceDeleted += OnInstanceDeleted;
        _entityService.OnArchetypeDeleted += OnArchetypeDeleted;
        _eventStreamStore.EventAppended += OnEventAppended;
        _ = Task.Run(FlushActivityLoopAsync);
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

    /// <summary>Broadcasts a stream folder change to every browser.</summary>
    private void OnEventStreamFolderChanged(EventStream eventStream)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("StreamFolderChanged", eventStream.Id, eventStream.Folder, CancellationToken.None);

        _logger.LogDebug("Pushed stream folder change for {StreamId}", eventStream.Id);
    }

    /// <summary>Broadcasts a stream's unread-flag change to every browser.</summary>
    private void OnEventStreamUnreadChanged(EventStream eventStream)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("StreamUnreadChanged", eventStream.Id, eventStream.Unread, CancellationToken.None);

        _logger.LogDebug("Pushed unread change for {StreamId}: {Unread}", eventStream.Id, eventStream.Unread);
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

    /// <summary>Pushes the template share failures to every browser.</summary>
    /// <remarks>Browsers that missed the push read the pending report from the hub; only admins render it.</remarks>
    /// <param name="failures">The bundles that failed to publish, with the reason for each.</param>
    public void PushTemplateShareFailures(IReadOnlyList<TemplateShareFailure> failures)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("TemplateShareReport", failures, CancellationToken.None);

        _logger.LogDebug("Pushed template share report: {FailureCount} failure(s)", failures.Count);
    }

    /// <summary>Broadcasts an archetype deletion to every browser.</summary>
    private void OnArchetypeDeleted(string archetypeId)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("ArchetypeDeleted", archetypeId, CancellationToken.None);

        _logger.LogDebug("Pushed archetype deletion for {ArchetypeId}", archetypeId);
    }

    /// <summary>Buffers a stream's appended event for the next activity flush.</summary>
    /// <remarks>
    /// The last write wins, so the buffered value only moves forward: appends are serialized per stream, and a
    /// later append carries a later timestamp.
    /// </remarks>
    /// <param name="streamId">Id of the stream that received the event.</param>
    /// <param name="envelope">The persisted event, carrying its timestamp.</param>
    private void OnEventAppended(string streamId, EventEnvelope envelope)
    {
        _pendingActivity[streamId] = envelope.Timestamp;
    }

    /// <summary>Flushes the buffered last-event timestamps on every tick of the activity timer.</summary>
    private async Task FlushActivityLoopAsync()
    {
        while (await _activityTimer.WaitForNextTickAsync())
            FlushActivity();
    }

    /// <summary>Pushes each buffered stream's last event time and empties the map.</summary>
    private void FlushActivity()
    {
        foreach (KeyValuePair<string, DateTimeOffset> entry in _pendingActivity)
        {
            if (!_pendingActivity.TryRemove(entry.Key, out DateTimeOffset timestamp))
                continue;

            _ = _hubContext.Clients
                .All
                .SendAsync("StreamLastEventChanged", entry.Key, timestamp, CancellationToken.None);

            _logger.LogDebug("Pushed last event time {Timestamp} for stream {StreamId}", timestamp, entry.Key);
        }
    }
}
