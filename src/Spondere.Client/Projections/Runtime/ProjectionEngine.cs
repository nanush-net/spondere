using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Events;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Infrastructure;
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

    /// <summary>The events held while state is loading, keyed by event stream id.</summary>
    /// <value>
    /// Key: the id of the stream the event was appended to. Value: the envelopes the bus delivered for that
    /// stream, in arrival order. Empty once activation finishes. Never null.
    /// </value>
    private readonly Dictionary<string, List<EventEnvelope>> _pendingEvents = [];

    /// <summary>The streams whose events are still being buffered rather than reduced.</summary>
    /// <value>Empty once activation finishes. Never null.</value>
    private readonly HashSet<string> _bufferingStreams = [];
    private readonly Lock _pendingLock = new();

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

    /// <summary>Activates the projection: subscribes first, loads or rebuilds state, replays what arrived, and pins content.</summary>
    /// <remarks>
    /// The subscription comes before the load. Reading the stream takes time, and an event appended during the
    /// read would otherwise be lost between the read's last sequence number and the subscription that starts
    /// after it. Events that arrive while state is loading are buffered and reduced once the load is done.
    /// The buffered replay does not notify: the caller gets one full change at the end, as before.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the activation.</param>
    internal async Task ActivateAsync(CancellationToken cancellationToken)
    {
        SubscribeToStreams();

        foreach (string eventStreamId in _definition.EventStreamIds)
            await LoadOrRebuildStateAsync(eventStreamId, cancellationToken);

        ReplayPendingEvents();

        PinStateContentRefs();
        NotifyStateChanged(ProjectionChange.Full);
    }

    /// <summary>Subscribes to every stream's bus and starts buffering what arrives.</summary>
    /// <remarks>Buffering is what makes the read that follows safe: a stream is marked before its subscription exists, so no event can slip past unrecorded.</remarks>
    private void SubscribeToStreams()
    {
        lock (_pendingLock)
        {
            foreach (string eventStreamId in _definition.EventStreamIds)
            {
                _pendingEvents[eventStreamId] = [];
                _bufferingStreams.Add(eventStreamId);
            }
        }

        foreach (string eventStreamId in _definition.EventStreamIds)
        {
            IDisposable subscription = _busRegistry.GetOrCreate(eventStreamId).Subscribe(OnLiveEvent);
            _busSubscriptions.Add(subscription);
        }
    }

    /// <summary>Loads state from the cache and catches it up, or rebuilds it in full when the cache is missing or stale.</summary>
    /// <param name="eventStreamId">Id of the stream to load.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    private async Task LoadOrRebuildStateAsync(string eventStreamId, CancellationToken cancellationToken)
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
    }

    /// <summary>Reduces the events that arrived during the load, dropping those the load already covered, and ends buffering.</summary>
    /// <remarks>
    /// The load brought state up to its last sequence number, so an event at or below that number is already
    /// reduced and reducing it again would duplicate it. The comparison is the whole deduplication rule, and it
    /// is the same one the catch-up read uses.
    /// </remarks>
    private void ReplayPendingEvents()
    {
        lock (_pendingLock)
        {
            foreach (KeyValuePair<string, List<EventEnvelope>> entry in _pendingEvents)
            {
                foreach (EventEnvelope envelope in entry.Value)
                {
                    if (envelope.Seq is not null && envelope.Seq.Value <= _state.LastSeq)
                        continue;

                    _reducer.ReduceEvent(_state, entry.Key, envelope);
                }

                entry.Value.Clear();
            }

            _bufferingStreams.Clear();
        }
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
    /// <param name="loopContext">The loop iterations the stream's node runs in, or null outside a loop.</param>
    internal void OnContentStreamCreated(IContentStream contentStream, IReadOnlyList<LoopContextEntry>? loopContext)
    {
        _streamBinder.BindStream(contentStream, loopContext);
    }

    /// <summary>Handles one event from the bus: buffers it during activation, reduces it otherwise.</summary>
    /// <remarks>
    /// Buffering is decided under the lock and the envelope is copied into the buffer there, so the switch from
    /// buffering to reducing happens exactly once and no event is both buffered and reduced or neither.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream the event was appended to.</param>
    /// <param name="envelope">The appended event.</param>
    private void OnLiveEvent(string eventStreamId, EventEnvelope envelope)
    {
        lock (_pendingLock)
        {
            if (_bufferingStreams.Contains(eventStreamId))
            {
                _pendingEvents[eventStreamId].Add(envelope);
                return;
            }
        }

        ReduceAndNotify(eventStreamId, envelope);
    }

    /// <summary>Reduces one live event into state and reports the change.</summary>
    /// <param name="eventStreamId">Id of the stream the event was appended to.</param>
    /// <param name="envelope">The event to reduce.</param>
    private void ReduceAndNotify(string eventStreamId, EventEnvelope envelope)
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
