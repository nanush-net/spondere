using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Events;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Projections;

// Generic projection engine. Coordinates lifecycle (activate/deactivate),
// delegates reduction to ProjectionReducer, stream binding to StreamBinder,
// state serialization to StateSerializer, and value extraction to
// FieldValueExtractor. The same code runs every projection. (D-ES-017, D-ES-027)
//
// Lifecycle:
//   ActivateAsync - load cache, catch up via ReadAfter (or full rebuild on
//     miss/corrupt/hash mismatch), subscribe to event bus for live events,
//     pin content refs on state.
//   DeactivateAsync - unsubscribe from bus, unbind content streams, write cache,
//     unpin all content refs.
//   OnContentStreamCreated - called when GraphRuntime creates a new IContentStream.
//     Delegates to StreamBinder which subscribes to matching channels.
//
// State change: the engine fires StateChanged whenever the reducer mutates
// state or the stream binder updates state. The UI listens and re-renders.
internal sealed class ProjectionEngine
{
    private readonly ProjectionDefinition _definition;
    private readonly IEventStreamStore _eventStreamStore;
    private readonly EventBusRegistry _busRegistry;
    private readonly StateCache _cache;
    private readonly ContentCache _contentCache;

    private readonly ProjectionReducer _reducer;
    private readonly StreamBinder _streamBinder;
    private readonly ContentRefScanner _refScanner;

    private ProjectionState _state;
    private readonly List<IDisposable> _busSubscriptions = [];

    internal event Action<ProjectionState, ProjectionChange>? StateChanged;

    internal ProjectionState CurrentState => _state;

    internal ProjectionEngine(
        ProjectionDefinition definition,
        IEventStreamStore eventStreamStore,
        EventBusRegistry busRegistry,
        StateCache cache,
        ContentCache contentCache)
    {
        _definition = definition;
        _eventStreamStore = eventStreamStore;
        _busRegistry = busRegistry;
        _cache = cache;
        _contentCache = contentCache;
        _state = ProjectionState.FromShape(definition.StateShape);
        _reducer = new ProjectionReducer(definition);
        _streamBinder = new StreamBinder(definition, _state, NotifyStateChanged);
        _refScanner = new ContentRefScanner(definition.StateShape);
    }

    // Activate: load cache, catch up from server, subscribe to live events,
    // pin content refs on state.
    internal async Task ActivateAsync(CancellationToken cancellationToken)
    {
        foreach (string eventStreamId in _definition.EventStreamIds)
        {
            CacheData? cached = _cache.Load(eventStreamId, _definition.Name);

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

    // Deactivate: unsubscribe, unbind streams, unpin content, write cache.
    internal async Task DeactivateAsync(CancellationToken cancellationToken)
    {
        foreach (IDisposable subscription in _busSubscriptions)
            subscription.Dispose();
        _busSubscriptions.Clear();

        _streamBinder.UnbindAll();
        _contentCache.UnpinAll();

        string serializedState = StateSerializer.Serialize(_state);

        foreach (string eventStreamId in _definition.EventStreamIds)
        {
            CacheData data = new(eventStreamId, _state.LastSeq, _definition.ConfigHash, serializedState);
            await _cache.SaveAsync(eventStreamId, _definition.Name, data, cancellationToken);
        }
    }

    // Called when GraphRuntime creates a new IContentStream. Delegates to
    // the stream binder which checks NodeTypeFilter and subscribes to
    // matching channels.
    internal void OnContentStreamCreated(IContentStream contentStream)
    {
        _streamBinder.BindStream(contentStream);
    }

    // Live event handler - wired to the event bus subscriber.
    private void OnLiveEvent(string eventStreamId, EventEnvelope envelope)
    {
        ProjectionChange change = _reducer.ReduceEvent(_state, eventStreamId, envelope);
        PinStateContentRefs();
        NotifyStateChanged(change);
    }

    // Catch-up path: load cache, ReadAfter(last_seq), feed events to reducer.
    private async Task CatchUpAsync(string eventStreamId, CacheData cached, CancellationToken cancellationToken)
    {
        StateSerializer.Deserialize(_state, cached.SerializedState);

        IReadOnlyList<string> lines = await _eventStreamStore.ReadAfterAsync(eventStreamId, cached.LastSeq, cancellationToken);
        List<EventEnvelope> events = DeserializeEvents(lines);

        foreach (EventEnvelope envelope in events)
            _reducer.ReduceEvent(_state, eventStreamId, envelope);
    }

    // Full rebuild path: ReadAll, feed all events to reducer, save cache.
    private async Task FullRebuildAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = await _eventStreamStore.ReadAllAsync(eventStreamId, cancellationToken);
        List<EventEnvelope> events = DeserializeEvents(lines);

        foreach (EventEnvelope envelope in events)
            _reducer.ReduceEvent(_state, eventStreamId, envelope);

        string serializedState = StateSerializer.Serialize(_state);
        CacheData data = new(eventStreamId, _state.LastSeq, _definition.ConfigHash, serializedState);
        await _cache.SaveAsync(eventStreamId, _definition.Name, data, cancellationToken);
    }

    // Deserialize raw JSON lines (from IEventStreamStore) into EventEnvelope list.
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

    // Pin all content_refs found in state so they are not evicted while
    // the projection is active.
    private void PinStateContentRefs()
    {
        foreach (string contentRef in _refScanner.Scan(_state))
        {
            if (!string.IsNullOrEmpty(contentRef))
                _contentCache.Pin(contentRef);
        }
    }

    private void NotifyStateChanged(ProjectionChange change)
    {
        StateChanged?.Invoke(_state, change);
    }
}
