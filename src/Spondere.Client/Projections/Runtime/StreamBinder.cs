using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;

namespace Spondere.Client.Projections;

// Stream binder: manages content stream channel subscriptions and applies
// live tokens to projection state via GetOrCreate semantics. Owns the
// channel binding lifecycle (subscribe on stream creation, unsubscribe on
// deactivate). (D-ES-017 layer 2, D-GE-056)
//
// The engine owns the ProjectionState; the binder receives a reference to
// the same mutable object and applies token updates to it. The engine
// provides a state-changed callback so the binder can notify it after
// token updates.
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

    // Called when GraphRuntime creates a new IContentStream. Checks stream
    // bindings in the definition, subscribes to matching channels.
    internal void BindStream(IContentStream contentStream)
    {
        foreach (StreamBinding binding in _definition.StreamBindings)
        {
            if (binding.NodeTypeFilter is not null && binding.NodeTypeFilter != contentStream.NodeType)
                continue;

            IContentChannel channel = contentStream.GetChannel(binding.ChannelKind);
            Action<string> tokenHandler = token => ApplyLiveToken(binding, contentStream.NodeId, contentStream.RunId, token);

            channel.TokenWritten += tokenHandler;
            _channelBindings.Add((channel, tokenHandler));
        }
    }

    // Unsubscribe from all channel token handlers.
    internal void UnbindAll()
    {
        foreach ((IContentChannel channel, Action<string> handler) in _channelBindings)
            channel.TokenWritten -= handler;

        _channelBindings.Clear();
    }

    // Apply a live token from a content stream channel to state.
    // GetOrCreate: find matching item, append token to content field.
    // If no match, create item from CreateFields, then append.
    // If matching item is not Streaming, ignore (stream is late).
    private void ApplyLiveToken(StreamBinding binding, string nodeId, Guid runId, string token)
    {
        if (!_state.CollectionSlots.TryGetValue(binding.TargetSlot, out List<CollectionItem>? collection))
            return;

        CollectionItem? matchingItem = null;
        foreach (CollectionItem item in collection)
        {
            if (FieldValueExtractor.MatchesItem(binding.MatchConditions, item, eventStreamId: null, envelope: null, streamNodeId: nodeId, streamRunId: runId))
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

        // No match: create new item from CreateFields, then append token.
        CollectionItem newItem = new();
        foreach (FieldMapping field in binding.CreateFields)
        {
            object? value = FieldValueExtractor.ExtractValue(field, eventStreamId: null, envelope: null, streamNodeId: nodeId, streamRunId: runId);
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