using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Projections;
using Spondere.Client.Services;
using Spondere.Client.Services.Projections;

namespace Spondere.Client.Hubs;

/// <summary>Bridges projection state changes to the browsers watching a stream.</summary>
/// <remarks>
/// Subscribes to the projection service once and routes each change to the stream's SignalR group, which keeps
/// the projection service free of SignalR dependencies. The hub context is thread-safe, so it can be called
/// from any thread without marshalling.
/// Delta changes are coalesced per stream and projection, then flushed on a timer, so the push rate is bounded
/// independently of the mutation rate. A full change is sent as it arrives.
/// </remarks>
internal sealed class StreamNotifier
{
    /// <summary>The time between coalesced delta flushes.</summary>
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(50);

    private readonly IHubContext<StreamHub> _hubContext;
    private readonly ProjectionService _projectionService;
    private readonly ILogger<StreamNotifier> _logger;

    /// <summary>The delta buffered per stream and projection, waiting for the next flush.</summary>
    /// <remarks>
    /// Entries are not removed after a drain: an empty entry costs one lock and one null reference. The map is
    /// bounded by the number of stream and projection pairs opened in the process.
    /// </remarks>
    private readonly ConcurrentDictionary<(string StreamId, string ProjectionId), PendingChange> _pending = new();

    private readonly PeriodicTimer _flushTimer = new(FlushInterval);

    public StreamNotifier(
        IHubContext<StreamHub> hubContext,
        ProjectionService projectionService,
        ILogger<StreamNotifier> logger)
    {
        _hubContext = hubContext;
        _projectionService = projectionService;
        _logger = logger;
    }

    /// <summary>Wires the state change subscription and starts the flush loop.</summary>
    /// <remarks>Called once at startup. The flush loop runs until the process exits.</remarks>
    internal void Start()
    {
        _projectionService.StateChanged += OnProjectionStateChanged;
        _ = Task.Run(FlushPendingLoopAsync);
        _logger.LogInformation("Stream notifier started");
    }

    /// <summary>Sends a full change, or buffers a delta for the next flush.</summary>
    /// <remarks>
    /// Runs on the engine's thread. A full change is sent immediately: the browser needs the whole state without
    /// delay. Any delta still buffered for the same projection is dropped after the send, because a delta arriving
    /// on top of the full state would apply mutations the state already holds.
    /// </remarks>
    /// <param name="streamId">Id of the stream the change belongs to.</param>
    /// <param name="projectionId">Id of the projection the change belongs to.</param>
    /// <param name="state">The projection's new state, or null for a delta change.</param>
    /// <param name="change">What changed in the state.</param>
    private void OnProjectionStateChanged(
        string streamId,
        string projectionId,
        ProjectionState? state,
        ProjectionChange change)
    {
        if (state is not null)
        {
            SendChange(streamId, projectionId, state, change);

            if (_pending.TryGetValue((streamId, projectionId), out PendingChange? pending))
                pending.Drain();

            return;
        }

        _pending.GetOrAdd((streamId, projectionId), _ => new PendingChange()).Merge(change);
    }

    /// <summary>Flushes the buffered deltas on every tick of the flush timer.</summary>
    private async Task FlushPendingLoopAsync()
    {
        while (await _flushTimer.WaitForNextTickAsync())
            FlushPending();
    }

    /// <summary>Sends every buffered delta and empties the entries.</summary>
    private void FlushPending()
    {
        foreach (KeyValuePair<(string StreamId, string ProjectionId), PendingChange> entry in _pending)
        {
            ProjectionChange? change = entry.Value.Drain();
            if (change is null)
                continue;

            SendChange(entry.Key.StreamId, entry.Key.ProjectionId, null, change);
        }
    }

    /// <summary>Sends one state change to the stream's group without awaiting the send.</summary>
    /// <param name="streamId">Id of the stream the change belongs to.</param>
    /// <param name="projectionId">Id of the projection the change belongs to.</param>
    /// <param name="state">The projection's new state, or null for a delta change.</param>
    /// <param name="change">What changed in the state.</param>
    private void SendChange(
        string streamId,
        string projectionId,
        ProjectionState? state,
        ProjectionChange change)
    {
        _ = _hubContext.Clients
            .Group($"stream-{streamId}")
            .SendAsync("ProjectionStateChanged", streamId, projectionId, state, change, CancellationToken.None);
    }

    /// <summary>The delta changes buffered for one projection of one stream between flushes.</summary>
    /// <remarks>
    /// The merge runs under one lock, so a flush never observes a half-merged change. The flush loop drains and
    /// clears under that same lock, so a change is sent exactly once.
    /// </remarks>
    private sealed class PendingChange
    {
        /// <summary>The item field that identifies an item within a collection slot.</summary>
        private const string SeqFieldName = "seq";

        private readonly Lock _entryLock = new();
        private ProjectionChange? _pendingChange;

        /// <summary>Folds a delta into the buffered change.</summary>
        /// <remarks>
        /// A value slot keeps the incoming value. A collection slot keeps both lists, matching updated items by
        /// sequence number and keeping the incoming version. The higher last sequence number wins.
        /// </remarks>
        /// <param name="incoming">The delta to fold in.</param>
        internal void Merge(ProjectionChange incoming)
        {
            lock (_entryLock)
                _pendingChange = _pendingChange is null ? incoming : MergeChanges(_pendingChange, incoming);
        }

        /// <summary>Takes the buffered change and empties the entry.</summary>
        /// <returns>The buffered change, or null when nothing is buffered.</returns>
        internal ProjectionChange? Drain()
        {
            lock (_entryLock)
            {
                ProjectionChange? drained = _pendingChange;
                _pendingChange = null;
                return drained;
            }
        }

        private static ProjectionChange MergeChanges(ProjectionChange pending, ProjectionChange incoming) =>
            new(
                MergeValueSlots(pending.ChangedValueSlots, incoming.ChangedValueSlots),
                MergeCollectionChanges(pending.ChangedCollectionSlots, incoming.ChangedCollectionSlots),
                Math.Max(pending.LastSeq, incoming.LastSeq));

        /// <summary>Folds two value slot lists together, keeping one entry per slot name and the incoming value.</summary>
        private static List<ValueSlotChange> MergeValueSlots(
            IReadOnlyList<ValueSlotChange> pending,
            IReadOnlyList<ValueSlotChange> incoming)
        {
            List<ValueSlotChange> merged = [.. pending];

            foreach (ValueSlotChange incomingSlot in incoming)
            {
                int index = merged.FindIndex(existing => existing.SlotName == incomingSlot.SlotName);
                if (index < 0)
                    merged.Add(incomingSlot);
                else
                    merged[index] = incomingSlot;
            }

            return merged;
        }

        /// <summary>Folds two collection change lists together, keeping one entry per slot name.</summary>
        private static List<ProjectionChange.CollectionChange> MergeCollectionChanges(
            IReadOnlyList<ProjectionChange.CollectionChange> pending,
            IReadOnlyList<ProjectionChange.CollectionChange> incoming)
        {
            List<ProjectionChange.CollectionChange> merged = [.. pending];

            foreach (ProjectionChange.CollectionChange incomingChange in incoming)
            {
                int index = merged.FindIndex(existing => existing.SlotName == incomingChange.SlotName);
                if (index < 0)
                    merged.Add(incomingChange);
                else
                    merged[index] = MergeCollectionChange(merged[index], incomingChange);
            }

            return merged;
        }

        /// <summary>Folds two changes to the same collection slot together, keeping the incoming item version.</summary>
        /// <remarks>
        /// A slot's ceiling can add and remove in the same window: an item appended and then trimmed away appears
        /// in both lists, and the reader appends before it removes, which leaves the item gone.
        /// </remarks>
        private static ProjectionChange.CollectionChange MergeCollectionChange(
            ProjectionChange.CollectionChange pending,
            ProjectionChange.CollectionChange incoming) =>
            new(
                incoming.SlotName,
                MergeItems(pending.AddedItems, incoming.AddedItems),
                MergeItems(pending.UpdatedItems, incoming.UpdatedItems),
                MergeItems(pending.RemovedItems, incoming.RemovedItems));

        /// <summary>Folds two item lists together, matching items by sequence number and keeping the incoming version.</summary>
        /// <remarks>An item carrying no sequence number cannot be matched, so it is always kept as a distinct entry.</remarks>
        private static List<CollectionItem> MergeItems(IReadOnlyList<CollectionItem> pending, IReadOnlyList<CollectionItem> incoming)
        {
            List<CollectionItem> merged = [.. pending];

            foreach (CollectionItem incomingItem in incoming)
            {
                int index = IndexOfSeq(merged, incomingItem);
                if (index < 0)
                    merged.Add(incomingItem);
                else
                    merged[index] = incomingItem;
            }

            return merged;
        }

        /// <summary>Finds the item with the given item's sequence number.</summary>
        /// <param name="items">The items to search.</param>
        /// <param name="candidate">The item whose sequence number is sought.</param>
        /// <returns>The index of the matching item, or -1 when no item matches or the candidate carries no sequence number.</returns>
        private static int IndexOfSeq(IReadOnlyList<CollectionItem> items, CollectionItem candidate)
        {
            object? candidateSeq = candidate.GetField(SeqFieldName);
            if (candidateSeq is null)
                return -1;

            for (int index = 0; index < items.Count; index++)
            {
                if (Equals(items[index].GetField(SeqFieldName), candidateSeq))
                    return index;
            }

            return -1;
        }
    }
}
