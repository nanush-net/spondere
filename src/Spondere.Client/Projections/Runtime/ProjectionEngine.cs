using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Events;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Projections;

/// <summary>Runs one projection: its lifecycle, its reduction, and its state.</summary>
/// <remarks>
/// Generic: the same code runs every projection, and the definition supplies what differs. Reduction is delegated
/// to the reducer, live tokens to the stream binder, state storage to the state cache, and value extraction to
/// the field value extractor.
/// Activation loads the cache and catches up from the stream, or rebuilds in full when the cache is missing,
/// unreadable, or was built from a different definition, then subscribes to the stream's bus and pins the
/// content references the state holds. Deactivation unsubscribes, unbinds the streams, unpins the content, and
/// writes the cache.
/// A state change notification fires whenever the reducer or the stream binder mutates state.
/// </remarks>
internal sealed class ProjectionEngine
{
    private readonly ProjectionDefinition _definition;
    private readonly string _owner;
    private readonly IEventStreamStore _eventStreamStore;
    private readonly EventBusRegistry _busRegistry;
    private readonly StateCache _cache;
    private readonly ContentCache _contentCache;

    private readonly ProjectionReducer _reducer;
    private readonly StreamBinder _streamBinder;
    private readonly ContentRefScanner _refScanner;

    private ProjectionState _state;
    private readonly List<IDisposable> _busSubscriptions = [];

    /// <summary>Raised after state is mutated.</summary>
    internal event Action<ProjectionState, ProjectionChange>? StateChanged;

    /// <summary>The projection's current state.</summary>
    internal ProjectionState CurrentState => _state;

    /// <summary>Creates an engine for one projection on one stream.</summary>
    /// <param name="definition">The projection definition to run.</param>
    /// <param name="eventStreamId">Id of the stream the projection runs on. Identifies the engine as a pin owner.</param>
    /// <param name="eventStreamStore">The store the projection reads its history from.</param>
    /// <param name="busRegistry">The registry of the streams' event buses.</param>
    /// <param name="cache">The state cache.</param>
    /// <param name="contentCache">The content cache the projection pins its displayed content in.</param>
    internal ProjectionEngine(
        ProjectionDefinition definition,
        string eventStreamId,
        IEventStreamStore eventStreamStore,
        EventBusRegistry busRegistry,
        StateCache cache,
        ContentCache contentCache)
    {
        _definition = definition;
        _owner = OwnerOf(eventStreamId, definition.Id);
        _eventStreamStore = eventStreamStore;
        _busRegistry = busRegistry;
        _cache = cache;
        _contentCache = contentCache;
        _state = ProjectionState.FromShape(definition.StateShape);
        _reducer = new ProjectionReducer(definition);
        _streamBinder = new StreamBinder(definition, _state, NotifyStateChanged);
        _refScanner = new ContentRefScanner(definition.StateShape);
    }

    /// <summary>Activates the projection: loads or rebuilds state, subscribes to live events, and pins content.</summary>
    /// <param name="cancellationToken">Cancels the activation.</param>
    internal async Task ActivateAsync(CancellationToken cancellationToken)
    {
        foreach (string eventStreamId in _definition.EventStreamIds)
        {
            CacheData? cached = _cache.Load(eventStreamId, _definition.Id);

            if (cached is not null && cached.ProjectionConfigHash == _definition.ConfigHash)
            {
                await CatchUpAsync(eventStreamId, cached, cancellationToken);
            }
            else
            {
                await FullRebuildAsync(eventStreamId, cancellationToken);
            }

            IDisposable subscription = _busRegistry.GetOrCreate(eventStreamId).Subscribe(OnLiveEvent);
            _busSubscriptions.Add(subscription);
        }

        PinStateContentRefs();
        NotifyStateChanged(ProjectionChange.Full);
    }

    /// <summary>Deactivates the projection: unsubscribes, unbinds streams, unpins content, and writes the cache.</summary>
    /// <param name="cancellationToken">Cancels the deactivation.</param>
    internal async Task DeactivateAsync(CancellationToken cancellationToken)
    {
        foreach (IDisposable subscription in _busSubscriptions)
            subscription.Dispose();
        _busSubscriptions.Clear();

        _streamBinder.UnbindAll();
        _contentCache.UnpinAll(_owner);

        string serializedState = StateSerializer.Serialize(_state);

        foreach (string eventStreamId in _definition.EventStreamIds)
        {
            CacheData data = new(eventStreamId, _state.LastSeq, _definition.ConfigHash, serializedState);
            await _cache.SaveAsync(eventStreamId, _definition.Id, data, cancellationToken);
        }
    }

    /// <summary>Binds a newly created content stream to the projection.</summary>
    /// <param name="contentStream">The stream that was created.</param>
    internal void OnContentStreamCreated(IContentStream contentStream)
    {
        _streamBinder.BindStream(contentStream);
    }

    private void OnLiveEvent(string eventStreamId, EventEnvelope envelope)
    {
        ProjectionChange change = _reducer.ReduceEvent(_state, eventStreamId, envelope);
        PinStateContentRefs();
        NotifyStateChanged(change);
    }

    /// <summary>Catches state up from the cached sequence number.</summary>
    /// <param name="eventStreamId">Id of the stream to catch up from.</param>
    /// <param name="cached">The cached state to load.</param>
    /// <param name="cancellationToken">Cancels the catch-up.</param>
    private async Task CatchUpAsync(string eventStreamId, CacheData cached, CancellationToken cancellationToken)
    {
        StateSerializer.Deserialize(_state, cached.SerializedState);

        IReadOnlyList<string> lines = await _eventStreamStore.ReadAfterAsync(eventStreamId, cached.LastSeq, cancellationToken);
        List<EventEnvelope> events = DeserializeEvents(lines);

        foreach (EventEnvelope envelope in events)
            _reducer.ReduceEvent(_state, eventStreamId, envelope);
    }

    /// <summary>Rebuilds state from the whole stream and writes the cache.</summary>
    /// <param name="eventStreamId">Id of the stream to rebuild from.</param>
    /// <param name="cancellationToken">Cancels the rebuild.</param>
    private async Task FullRebuildAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = await _eventStreamStore.ReadAllAsync(eventStreamId, cancellationToken);
        List<EventEnvelope> events = DeserializeEvents(lines);

        foreach (EventEnvelope envelope in events)
            _reducer.ReduceEvent(_state, eventStreamId, envelope);

        string serializedState = StateSerializer.Serialize(_state);
        CacheData data = new(eventStreamId, _state.LastSeq, _definition.ConfigHash, serializedState);
        await _cache.SaveAsync(eventStreamId, _definition.Id, data, cancellationToken);
    }

    /// <summary>Deserializes the stream store's raw lines into events.</summary>
    /// <param name="lines">The serialized events to read.</param>
    /// <returns>The events that deserialized. A line that does not deserialize is skipped.</returns>
    private static List<EventEnvelope> DeserializeEvents(IReadOnlyList<string> lines)
    {
        List<EventEnvelope> events = new(lines.Count);
        foreach (string line in lines)
        {
            EventEnvelope? envelope = JsonSerializer.Deserialize<EventEnvelope>(line, SpondereJson.Options);
            if (envelope is not null)
                events.Add(envelope);
        }

        return events;
    }

    /// <summary>Pins every content reference the state holds, so it is not evicted while the projection is active.</summary>
    private void PinStateContentRefs()
    {
        foreach (string contentRef in _refScanner.Scan(_state))
        {
            if (!string.IsNullOrEmpty(contentRef))
                _contentCache.Pin(contentRef, _owner);
        }
    }

    /// <summary>Builds the pin owner key for one projection on one stream.</summary>
    /// <param name="eventStreamId">Id of the stream the projection runs on.</param>
    /// <param name="projectionId">The projection's stable identifier.</param>
    /// <returns>The owner key. Never null.</returns>
    private static string OwnerOf(string eventStreamId, string projectionId) =>
        $"{eventStreamId}.{projectionId}";

    private void NotifyStateChanged(ProjectionChange change)
    {
        StateChanged?.Invoke(_state, change);
    }
}
