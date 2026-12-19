using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Events;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Client.Services.Content;
using Spondere.Client.Services.Tape;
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
/// Every mutation of <see cref="_state"/> runs under the engine's lock; state leaves the engine only as a
/// snapshot taken under that lock. The live state object is never handed out.
/// </remarks>
internal sealed class ProjectionEngine
{
    private readonly ProjectionDefinition _definition;
    private readonly string _owner;
    private readonly IEventStreamStore _eventStreamStore;
    private readonly EventBusRegistry _busRegistry;
    private readonly StateCache _cache;
    private readonly ContentCacheService _contentCache;

    private readonly ProjectionReducer _reducer;
    private readonly StreamBinder _streamBinder;
    private readonly ContentRefScanner _refScanner;
    private readonly ILogger _logger;

    private readonly Lock _engineLock = new();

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

    /// <summary>Raised after state is mutated. Invoked after the engine lock is released.</summary>
    /// <remarks>
    /// The state argument is a snapshot, or null for a delta change. A delta change carries the new values itself,
    /// so subscribers apply it to the state they already hold.
    /// </remarks>
    internal event Action<ProjectionState?, ProjectionChange>? StateChanged;

    /// <summary>Creates an engine for one projection on one stream.</summary>
    /// <param name="definition">The projection definition to run.</param>
    /// <param name="eventStreamId">Id of the stream the projection runs on. Identifies the engine as a pin owner.</param>
    /// <param name="eventStreamStore">The store the projection reads its history from.</param>
    /// <param name="busRegistry">The registry of the streams' event buses.</param>
    /// <param name="cache">The state cache.</param>
    /// <param name="contentCache">The content cache the projection pins its displayed content in.</param>
    /// <param name="logger">Logs a tape line that does not deserialize, so a torn read is visible instead of silent.</param>
    internal ProjectionEngine(
        ProjectionDefinition definition,
        string eventStreamId,
        IEventStreamStore eventStreamStore,
        EventBusRegistry busRegistry,
        StateCache cache,
        ContentCacheService contentCache,
        ILogger logger)
    {
        _definition = definition;
        _owner = OwnerOf(eventStreamId, definition.Id);
        _eventStreamStore = eventStreamStore;
        _busRegistry = busRegistry;
        _cache = cache;
        _contentCache = contentCache;
        _state = ProjectionState.FromShape(definition.StateShape);
        _reducer = new ProjectionReducer(definition);
        _streamBinder = new StreamBinder(definition, _state, OnStreamBinderChanged, _engineLock);
        _refScanner = new ContentRefScanner(definition.StateShape);
        _logger = logger;
    }

    /// <summary>Takes a consistent snapshot of the current state.</summary>
    /// <returns>A deep copy of the state, safe to read and serialize without further synchronization.</returns>
    internal ProjectionState GetSnapshot()
    {
        lock (_engineLock)
            return SnapshotStateLocked();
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

        lock (_engineLock)
            PinAllContentRefsLocked();

        PublishFull(ProjectionChange.Full);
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

        List<IDisposable> subscriptions = [];
        foreach (string eventStreamId in _definition.EventStreamIds)
            subscriptions.Add(_busRegistry.GetOrCreate(eventStreamId).Subscribe(OnLiveEvent));

        lock (_engineLock)
            _busSubscriptions.AddRange(subscriptions);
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
    /// The pending lock is released before each reduce; it is never held across the engine lock. Events that
    /// arrive during the replay are buffered for the next pass, so none are lost or applied out of order.
    /// </remarks>
    private void ReplayPendingEvents()
    {
        while (true)
        {
            List<KeyValuePair<string, List<EventEnvelope>>> drained = [];

            lock (_pendingLock)
            {
                foreach (KeyValuePair<string, List<EventEnvelope>> entry in _pendingEvents)
                {
                    if (entry.Value.Count > 0)
                        drained.Add(new KeyValuePair<string, List<EventEnvelope>>(entry.Key, [.. entry.Value]));
                    entry.Value.Clear();
                }

                if (drained.Count == 0)
                {
                    _bufferingStreams.Clear();
                    return;
                }
            }

            foreach (KeyValuePair<string, List<EventEnvelope>> entry in drained)
            {
                foreach (EventEnvelope envelope in entry.Value)
                {
                    lock (_engineLock)
                    {
                        if (envelope.Seq is not null && envelope.Seq.Value <= _state.LastSeq)
                            continue;

                        _reducer.ReduceEvent(_state, entry.Key, envelope);
                    }
                }
            }
        }
    }

    /// <summary>Deactivates the projection: unsubscribes, unbinds streams, unpins content, and writes the cache.</summary>
    /// <param name="cancellationToken">Cancels the deactivation.</param>
    internal async Task DeactivateAsync(CancellationToken cancellationToken)
    {
        string serializedState;
        long lastSeq;

        lock (_engineLock)
        {
            foreach (IDisposable subscription in _busSubscriptions)
                subscription.Dispose();
            _busSubscriptions.Clear();

            _streamBinder.UnbindAll();
            _contentCache.UnpinAll(_owner);

            serializedState = StateSerializer.Serialize(_state);
            lastSeq = _state.LastSeq;
        }

        foreach (string eventStreamId in _definition.EventStreamIds)
        {
            CacheData data = new(eventStreamId, lastSeq, _definition.ConfigHash, serializedState);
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
    /// Buffering is decided under the pending lock and the envelope is copied into the buffer there, so the switch from
    /// buffering to reducing happens exactly once and no event is both buffered and reduced or neither.
    /// An event that arrives after the bus subscriptions are gone is dropped: the tape holds it, and the next rebuild replays it.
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
        ProjectionChange publishedChange;

        lock (_engineLock)
        {
            if (_busSubscriptions.Count == 0)
                return;

            ProjectionChange change = _reducer.ReduceEvent(_state, eventStreamId, envelope);
            UpdateContentPinsLocked(change);
            publishedChange = SnapshotChangeLocked(change);
        }

        StateChanged?.Invoke(null, publishedChange);
    }

    /// <summary>Catches state up from the cached sequence number.</summary>
    /// <param name="eventStreamId">Id of the stream to catch up from.</param>
    /// <param name="cached">The cached state to load.</param>
    /// <param name="cancellationToken">Cancels the catch-up.</param>
    private async Task CatchUpAsync(string eventStreamId, CacheData cached, CancellationToken cancellationToken)
    {
        lock (_engineLock)
            StateSerializer.Deserialize(_state, cached.SerializedState);

        IReadOnlyList<string> lines = await _eventStreamStore.ReadAfterAsync(eventStreamId, cached.LastSeq, cancellationToken);
        List<EventEnvelope> events = DeserializeEvents(lines, eventStreamId);

        foreach (EventEnvelope envelope in events)
        {
            lock (_engineLock)
                _reducer.ReduceEvent(_state, eventStreamId, envelope);
        }
    }

    /// <summary>Rebuilds state from the whole stream and writes the cache.</summary>
    /// <param name="eventStreamId">Id of the stream to rebuild from.</param>
    /// <param name="cancellationToken">Cancels the rebuild.</param>
    private async Task FullRebuildAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = await _eventStreamStore.ReadAllAsync(eventStreamId, cancellationToken);
        List<EventEnvelope> events = DeserializeEvents(lines, eventStreamId);

        foreach (EventEnvelope envelope in events)
        {
            lock (_engineLock)
                _reducer.ReduceEvent(_state, eventStreamId, envelope);
        }

        string serializedState;
        long lastSeq;
        lock (_engineLock)
        {
            serializedState = StateSerializer.Serialize(_state);
            lastSeq = _state.LastSeq;
        }

        CacheData data = new(eventStreamId, lastSeq, _definition.ConfigHash, serializedState);
        await _cache.SaveAsync(eventStreamId, _definition.Id, data, cancellationToken);
    }

    /// <summary>Deserializes the stream store's raw lines into events.</summary>
    /// <param name="lines">The serialized events to read.</param>
    /// <param name="eventStreamId">Id of the stream the lines came from. Used only for the skip warning.</param>
    /// <returns>The events that deserialized. A line that does not deserialize is skipped.</returns>
    private List<EventEnvelope> DeserializeEvents(IReadOnlyList<string> lines, string eventStreamId)
    {
        List<EventEnvelope> events = new(lines.Count);
        foreach (string line in lines)
        {
            EventEnvelope? envelope = TapeLineReader.Read(line, eventStreamId, _logger);
            if (envelope is not null)
                events.Add(envelope);
        }

        return events;
    }

    /// <summary>Pins every content reference the state holds, so it is not evicted while the projection is active. Caller holds the engine lock.</summary>
    private void PinAllContentRefsLocked()
    {
        foreach (string contentRef in _refScanner.Scan(_state))
        {
            if (!string.IsNullOrEmpty(contentRef))
                _contentCache.Pin(contentRef, _owner);
        }
    }

    /// <summary>Updates the content pins for the references a change carries. Caller holds the engine lock.</summary>
    /// <remarks>
    /// Added and updated items pin their references, and the references are re-read from state under the lock,
    /// never taken from the change. Removed items unpin theirs: they left the state, so the projection no longer
    /// displays them, and the removal is read from the change because they are gone from state.
    /// </remarks>
    /// <param name="change">The change to update pins for.</param>
    private void UpdateContentPinsLocked(ProjectionChange change)
    {
        foreach (ValueSlotChange valueSlot in change.ChangedValueSlots)
        {
            foreach (string contentRef in _refScanner.ScanValueSlot(_state, valueSlot.SlotName))
            {
                if (!string.IsNullOrEmpty(contentRef))
                    _contentCache.Pin(contentRef, _owner);
            }
        }

        foreach (ProjectionChange.CollectionChange collectionChange in change.ChangedCollectionSlots)
        {
            foreach (string contentRef in _refScanner.ScanChangedItems(_state, collectionChange.SlotName, collectionChange.AddedItems))
            {
                if (!string.IsNullOrEmpty(contentRef))
                    _contentCache.Pin(contentRef, _owner);
            }

            foreach (string contentRef in _refScanner.ScanChangedItems(_state, collectionChange.SlotName, collectionChange.UpdatedItems))
            {
                if (!string.IsNullOrEmpty(contentRef))
                    _contentCache.Pin(contentRef, _owner);
            }

            foreach (string contentRef in _refScanner.ScanItemsDirect(collectionChange.SlotName, collectionChange.RemovedItems))
            {
                if (!string.IsNullOrEmpty(contentRef))
                    _contentCache.Unpin(contentRef, _owner);
            }
        }
    }

    /// <summary>Publishes a full state snapshot and its change to subscribers, outside the engine lock.</summary>
    /// <remarks>Used on activation, where subscribers hold no state to apply a delta to.</remarks>
    /// <param name="change">The change the mutation produced.</param>
    private void PublishFull(ProjectionChange change)
    {
        ProjectionState snapshot;
        ProjectionChange publishedChange;

        lock (_engineLock)
            (snapshot, publishedChange) = CaptureLocked(change);

        StateChanged?.Invoke(snapshot, publishedChange);
    }

    /// <summary>Publishes a change alone to subscribers, outside the engine lock.</summary>
    /// <remarks>The change carries the new values itself, so no state snapshot is taken.</remarks>
    /// <param name="change">The change the mutation produced.</param>
    private void PublishDelta(ProjectionChange change)
    {
        ProjectionChange publishedChange;

        lock (_engineLock)
            publishedChange = SnapshotChangeLocked(change);

        StateChanged?.Invoke(null, publishedChange);
    }

    /// <summary>Called by the stream binder after a live token mutated state. The binder calls this after releasing the engine lock.</summary>
    /// <param name="change">The change the token produced.</param>
    private void OnStreamBinderChanged(ProjectionChange change) => PublishDelta(change);

    /// <summary>Captures a snapshot of the state and a deep copy of the change. Caller holds the engine lock.</summary>
    /// <param name="change">The change to copy.</param>
    private (ProjectionState Snapshot, ProjectionChange Change) CaptureLocked(ProjectionChange change)
    {
        ProjectionState snapshot = SnapshotStateLocked();
        ProjectionChange publishedChange = SnapshotChangeLocked(change);
        return (snapshot, publishedChange);
    }

    /// <summary>Deep-copies the state. Caller holds the engine lock.</summary>
    private ProjectionState SnapshotStateLocked()
    {
        ProjectionState snapshot = new() { LastSeq = _state.LastSeq };

        foreach (KeyValuePair<string, object?> slot in _state.ValueSlots)
            snapshot.ValueSlots[slot.Key] = CopyValue(slot.Value);

        foreach (KeyValuePair<string, List<CollectionItem>> slot in _state.CollectionSlots)
        {
            List<CollectionItem> items = new(slot.Value.Count);
            foreach (CollectionItem item in slot.Value)
                items.Add(CopyItem(item));

            snapshot.CollectionSlots[slot.Key] = items;
        }

        return snapshot;
    }

    /// <summary>Copies a field value. Scalars pass through; anything else falls back to its string form so no live reference escapes.</summary>
    private static object? CopyValue(object? value) =>
        value is null or string or bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal or DateTime or DateTimeOffset or Guid
            ? value
            : value.ToString();

    /// <summary>Deep-copies one item's field dictionary.</summary>
    private static CollectionItem CopyItem(CollectionItem item)
    {
        CollectionItem copy = new();
        foreach (KeyValuePair<string, object?> field in item.Fields)
            copy.SetField(field.Key, CopyValue(field.Value));

        return copy;
    }

    /// <summary>Deep-copies the change, including the values its slots carry. Caller holds the engine lock.</summary>
    /// <param name="change">The change to copy.</param>
    /// <returns>The copied change, stamped with the state's current last sequence number.</returns>
    private ProjectionChange SnapshotChangeLocked(ProjectionChange change)
    {
        List<ValueSlotChange> valueSlots = new(change.ChangedValueSlots.Count);
        foreach (ValueSlotChange valueSlot in change.ChangedValueSlots)
            valueSlots.Add(new ValueSlotChange(valueSlot.SlotName, CopyValue(valueSlot.Value)));

        List<ProjectionChange.CollectionChange> collectionChanges = new(change.ChangedCollectionSlots.Count);
        foreach (ProjectionChange.CollectionChange collectionChange in change.ChangedCollectionSlots)
        {
            List<CollectionItem> added = [.. collectionChange.AddedItems.Select(CopyItem)];
            List<CollectionItem> updated = [.. collectionChange.UpdatedItems.Select(CopyItem)];
            List<CollectionItem> removed = [.. collectionChange.RemovedItems.Select(CopyItem)];
            collectionChanges.Add(new ProjectionChange.CollectionChange(
                collectionChange.SlotName, added, updated, removed));
        }

        return new ProjectionChange(valueSlots, collectionChanges, _state.LastSeq, change.IsFull);
    }

    /// <summary>Builds the pin owner key for one projection on one stream.</summary>
    /// <param name="eventStreamId">Id of the stream the projection runs on.</param>
    /// <param name="projectionId">The projection's stable identifier.</param>
    /// <returns>The owner key. Never null.</returns>
    private static string OwnerOf(string eventStreamId, string projectionId) =>
        $"{eventStreamId}.{projectionId}";
}
