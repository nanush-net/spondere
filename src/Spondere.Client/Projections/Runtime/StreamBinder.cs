using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;

namespace Spondere.Client.Projections;

/// <summary>Applies a content stream's live tokens to projection state.</summary>
/// <remarks>
/// Owns the channel binding lifecycle: it subscribes when a stream is created and unsubscribes on deactivation.
/// The engine owns the state and the binder writes to that same object, then notifies the engine of the change.
/// </remarks>
internal sealed class StreamBinder
{
    private readonly ProjectionDefinition _definition;
    private readonly ProjectionState _state;
    private readonly Action<ProjectionChange> _onStateChanged;
    private readonly List<(IContentChannel Channel, Action<string> TokenHandler)> _channelBindings = [];

    internal StreamBinder(ProjectionDefinition definition, ProjectionState state, Action<ProjectionChange> onStateChanged)
    {
        _definition = definition;
        _state = state;
        _onStateChanged = onStateChanged;
    }

    /// <summary>Subscribes to the channels of a newly created content stream.</summary>
    /// <remarks>Every binding in the definition is checked, and the stream's node type must match a binding's node type filter when it sets one.</remarks>
    /// <param name="contentStream">The stream that was created.</param>
    /// <param name="loopContext">The loop iterations the stream's node runs in, or null outside a loop.</param>
    internal void BindStream(IContentStream contentStream, IReadOnlyList<LoopContextEntry>? loopContext)
    {
        int? loopIteration = loopContext.GetLoopIteration();

        foreach (StreamBinding binding in _definition.StreamBindings)
        {
            if (binding.NodeTypeFilter is not null && binding.NodeTypeFilter != contentStream.NodeType)
                continue;

            IContentChannel channel = contentStream.GetChannel(binding.ChannelKind);
            Action<string> tokenHandler = token => ApplyLiveToken(binding, contentStream.NodeId, contentStream.RunId, token, loopIteration);

            channel.TokenWritten += tokenHandler;
            _channelBindings.Add((channel, tokenHandler));
        }
    }

    /// <summary>Unsubscribes from every bound channel.</summary>
    internal void UnbindAll()
    {
        foreach ((IContentChannel channel, Action<string> handler) in _channelBindings)
            channel.TokenWritten -= handler;

        _channelBindings.Clear();
    }

    /// <summary>Appends one live token to the item the binding targets.</summary>
    /// <remarks>
    /// Finds the item matching the binding's conditions and appends the token to its content field. When no item
    /// matches, creates one from the binding's create fields and appends the token to it. A matching item whose
    /// status is no longer Streaming is left alone, because the stream is late and its content is settled.
    /// </remarks>
    /// <param name="binding">The binding that matched the channel.</param>
    /// <param name="nodeId">The stream's node id.</param>
    /// <param name="runId">The stream's run id.</param>
    /// <param name="token">The token to append.</param>
    /// <param name="loopIteration">The loop iteration the stream's node runs in, or null outside a loop.</param>
    private void ApplyLiveToken(StreamBinding binding, string nodeId, Guid runId, string token, int? loopIteration)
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
                _onStateChanged(new ProjectionChange(
                    [],
                    [new ProjectionChange.CollectionChange(binding.TargetSlot, [], [matchingItem])]));
            }

            return;
        }

        CollectionItem newItem = new();
        foreach (FieldMapping field in binding.CreateFields)
        {
            object? value = FieldValueExtractor.ExtractValue(field, eventStreamId: null, envelope: null, streamNodeId: nodeId, streamRunId: runId, streamSeq, loopIteration);
            newItem.SetField(field.TargetItemFieldName, value);
        }

        string initialContent = newItem.GetField(binding.ContentItemField) as string ?? string.Empty;
        newItem.SetField(binding.ContentItemField, initialContent + token);
        collection.Add(newItem);
        _onStateChanged(new ProjectionChange(
            [],
            [new ProjectionChange.CollectionChange(binding.TargetSlot, [newItem], [])]));
    }
}
