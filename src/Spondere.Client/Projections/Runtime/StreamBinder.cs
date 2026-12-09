using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;

namespace Spondere.Client.Projections;

/// <summary>Applies a content stream's live tokens to projection state.</summary>
/// <remarks>
/// Owns the channel binding lifecycle: it subscribes when a stream is created, unsubscribes when the channel
/// closes or on deactivation. Dropping the binding on close releases the channel, and with it the text it
/// accumulated.
/// The engine owns the state and the binder writes to that same object, then notifies the engine of the change.
/// State mutation runs under the engine's lock, passed in at construction; the lock is released before the
/// state-changed callback fires, so subscriber code never runs under the engine lock.
/// </remarks>
internal sealed class StreamBinder
{
    private readonly ProjectionDefinition _definition;
    private readonly ProjectionState _state;
    private readonly Action<ProjectionChange> _onStateChanged;
    private readonly Lock _stateLock;
    private readonly List<(StreamBinding Binding, IContentChannel Channel, Action<string> TokenHandler, Action ClosedHandler)> _channelBindings = [];

    internal StreamBinder(ProjectionDefinition definition, ProjectionState state, Action<ProjectionChange> onStateChanged, Lock stateLock)
    {
        _definition = definition;
        _state = state;
        _onStateChanged = onStateChanged;
        _stateLock = stateLock;
    }

    /// <summary>Subscribes to the channels of a newly created content stream.</summary>
    /// <remarks>
    /// Every binding in the definition is checked, and the stream's node type must match a binding's node type filter when it sets one.
    /// Each binding is recorded and its closed handler attached under the engine lock, so a close that runs
    /// concurrently either happens first or finds the binding recorded.
    /// </remarks>
    /// <param name="contentStream">The stream that was created.</param>
    /// <param name="loopContext">The loop iterations the stream's node runs in, or null outside a loop.</param>
    internal void BindStream(IContentStream contentStream, IReadOnlyList<LoopContextEntry>? loopContext)
    {
        int? loopIteration = loopContext.GetLoopIteration();

        List<(StreamBinding Binding, IContentChannel Channel, Action<string> TokenHandler, Action ClosedHandler)> newBindings = [];
        foreach (StreamBinding binding in _definition.StreamBindings)
        {
            if (binding.NodeTypeFilter is not null && binding.NodeTypeFilter != contentStream.NodeType)
                continue;

            IContentChannel channel = contentStream.GetChannel(binding.ChannelKind);
            Action<string> tokenHandler = token => ApplyLiveToken(binding, contentStream.NodeId, contentStream.RunId, token, loopIteration);

            Action? closedHandler = null;
            closedHandler = () => UnbindClosedChannel(channel, tokenHandler, closedHandler!);

            channel.TokenWritten += tokenHandler;
            newBindings.Add((binding, channel, tokenHandler, closedHandler));
        }

        List<ProjectionChange.CollectionChange>? resynced;

        lock (_stateLock)
        {
            _channelBindings.AddRange(newBindings);

            foreach ((StreamBinding _, IContentChannel channel, Action<string> tokenHandler, Action closedHandler) in newBindings)
                channel.Closed += closedHandler;

            resynced = ResyncBindings(newBindings, contentStream.NodeId, contentStream.RunId, loopIteration);
        }

        if (resynced is { Count: > 0 })
            _onStateChanged(new ProjectionChange([], resynced, _state.LastSeq));
    }

    /// <summary>Unsubscribes from every bound channel. Caller must hold the engine lock.</summary>
    internal void UnbindAll()
    {
        foreach ((StreamBinding _, IContentChannel channel, Action<string> tokenHandler, Action closedHandler) in _channelBindings)
        {
            channel.TokenWritten -= tokenHandler;
            channel.Closed -= closedHandler;
        }

        _channelBindings.Clear();
    }

    /// <summary>Releases one binding when its channel closes.</summary>
    /// <remarks>
    /// Idempotency comes from the binding list itself: a binding removed here is gone before <see cref="UnbindAll"/>
    /// sees it, and a binding unbound there has already had its closed handler detached.
    /// </remarks>
    /// <param name="channel">The channel that closed.</param>
    /// <param name="tokenHandler">The token handler attached for the binding.</param>
    /// <param name="closedHandler">The closed handler attached for the binding.</param>
    private void UnbindClosedChannel(IContentChannel channel, Action<string> tokenHandler, Action closedHandler)
    {
        lock (_stateLock)
        {
            foreach (var binding in _channelBindings)
            {
                if (binding.Channel == channel && ReferenceEquals(binding.TokenHandler, tokenHandler) && ReferenceEquals(binding.ClosedHandler, closedHandler))
                {
                    _channelBindings.Remove(binding);
                    break;
                }
            }

            channel.TokenWritten -= tokenHandler;
            channel.Closed -= closedHandler;
        }
    }

    /// <summary>Sets each re-attached channel's target item to the channel's accumulated content.</summary>
    /// <remarks>
    /// A re-attach happens when the engine was rebuilt while the stream kept writing without a binding.
    /// The item's content field is set, not appended to, so content is never doubled.
    /// An item that is not Streaming is left alone, matching the token path.
    /// A missing item is created only when the channel holds content; otherwise the first token creates it.
    /// The caller holds the engine lock and fires the change notification after the lock is released.
    /// </remarks>
    /// <param name="bindings">The bindings just attached.</param>
    /// <param name="nodeId">The stream's node id.</param>
    /// <param name="runId">The stream's run id.</param>
    /// <param name="loopIteration">The loop iteration the stream's node runs in, or null outside a loop.</param>
    /// <returns>The per-slot collection changes the re-sync produced, or null when nothing changed.</returns>
    private List<ProjectionChange.CollectionChange>? ResyncBindings(
        List<(StreamBinding Binding, IContentChannel Channel, Action<string> TokenHandler, Action ClosedHandler)> bindings,
        string nodeId,
        Guid runId,
        int? loopIteration)
    {
        Dictionary<string, (List<CollectionItem> Added, List<CollectionItem> Updated)> bySlot = [];

        foreach ((StreamBinding binding, IContentChannel channel, Action<string> _, Action _) in bindings)
        {
            if (!_state.CollectionSlots.TryGetValue(binding.TargetSlot, out List<CollectionItem>? collection))
                continue;

            string content = channel.Content;

            CollectionItem? match = null;
            foreach (CollectionItem item in collection)
            {
                if (FieldValueExtractor.MatchesItem(binding.MatchConditions, item, eventStreamId: null, envelope: null, streamNodeId: nodeId, streamRunId: runId, streamSeq: _state.LastSeq, loopIteration))
                {
                    match = item;
                    break;
                }
            }

            if (match is null)
            {
                if (content.Length == 0)
                    continue;

                CollectionItem created = new();
                foreach (FieldMapping field in binding.CreateFields)
                {
                    object? value = FieldValueExtractor.ExtractValue(field, eventStreamId: null, envelope: null, streamNodeId: nodeId, streamRunId: runId, streamSeq: _state.LastSeq, loopIteration);
                    created.SetField(field.TargetItemFieldName, value);
                }

                created.SetField(binding.ContentItemField, content);
                collection.Add(created);
                Entry(bySlot, binding.TargetSlot).Added.Add(created);
                continue;
            }

            if (match.GetField("status") is string status && status != "Streaming")
                continue;

            if (string.Equals(match.GetField(binding.ContentItemField) as string ?? string.Empty, content, StringComparison.Ordinal))
                continue;

            match.SetField(binding.ContentItemField, content);
            Entry(bySlot, binding.TargetSlot).Updated.Add(match);
        }

        if (bySlot.Count == 0)
            return null;

        List<ProjectionChange.CollectionChange> changes = [];
        foreach (KeyValuePair<string, (List<CollectionItem> Added, List<CollectionItem> Updated)> entry in bySlot)
            changes.Add(new ProjectionChange.CollectionChange(entry.Key, entry.Value.Added, entry.Value.Updated, []));

        return changes;

        static (List<CollectionItem> Added, List<CollectionItem> Updated) Entry(
            Dictionary<string, (List<CollectionItem> Added, List<CollectionItem> Updated)> map, string slot) =>
            map.TryGetValue(slot, out (List<CollectionItem> Added, List<CollectionItem> Updated) value)
                ? value
                : map[slot] = ([], []);
    }

    /// <summary>Appends one live token to the item the binding targets.</summary>
    /// <remarks>
    /// Finds the item matching the binding's conditions and appends the token to its content field. When no item
    /// matches, creates one from the binding's create fields and appends the token to it. A matching item whose
    /// status is no longer Streaming is left alone, because the stream is late and its content is settled.
    /// The state mutation runs under the engine's lock; the change notification fires after the lock is released.
    /// </remarks>
    /// <param name="binding">The binding that matched the channel.</param>
    /// <param name="nodeId">The stream's node id.</param>
    /// <param name="runId">The stream's run id.</param>
    /// <param name="token">The token to append.</param>
    /// <param name="loopIteration">The loop iteration the stream's node runs in, or null outside a loop.</param>
    private void ApplyLiveToken(StreamBinding binding, string nodeId, Guid runId, string token, int? loopIteration)
    {
        ProjectionChange? change = null;

        lock (_stateLock)
        {
            if (!_state.CollectionSlots.TryGetValue(binding.TargetSlot, out List<CollectionItem>? collection))
                return;

            // A row created here has no event of its own, so it takes the newest reduced sequence as its position.
            // Reading it per token keeps the position current without the stream having to carry one.
            long streamSeq = _state.LastSeq;

            CollectionItem? matchingItem = null;
            foreach (CollectionItem item in collection)
            {
                if (FieldValueExtractor.MatchesItem(binding.MatchConditions, item, eventStreamId: null, envelope: null, streamNodeId: nodeId, streamRunId: runId, streamSeq, loopIteration))
                {
                    matchingItem = item;
                    break;
                }
            }

            if (matchingItem is not null)
            {
                object? status = matchingItem.GetField("status");
                if (status is string s && s == "Streaming")
                {
                    string currentContent = matchingItem.GetField(binding.ContentItemField) as string ?? string.Empty;
                    matchingItem.SetField(binding.ContentItemField, currentContent + token);
                    change = new ProjectionChange(
                        [],
                        [new ProjectionChange.CollectionChange(binding.TargetSlot, [], [matchingItem])],
                        streamSeq);
                }
            }
            else
            {
                CollectionItem newItem = new();
                foreach (FieldMapping field in binding.CreateFields)
                {
                    object? value = FieldValueExtractor.ExtractValue(field, eventStreamId: null, envelope: null, streamNodeId: nodeId, streamRunId: runId, streamSeq, loopIteration);
                    newItem.SetField(field.TargetItemFieldName, value);
                }

                string initialContent = newItem.GetField(binding.ContentItemField) as string ?? string.Empty;
                newItem.SetField(binding.ContentItemField, initialContent + token);
                collection.Add(newItem);
                change = new ProjectionChange(
                    [],
                    [new ProjectionChange.CollectionChange(binding.TargetSlot, [newItem], [])],
                    streamSeq);
            }
        }

        if (change is not null)
            _onStateChanged(change);
    }
}
