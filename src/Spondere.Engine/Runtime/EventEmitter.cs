using Spondere.Abstractions.Events;
using Spondere.Core.Content;
using Spondere.Core.Events;

namespace Spondere.Engine.Runtime;

// Engine-side IEventEmitter implementation. Wraps node semantic events
// in EventEnvelope and appends to IEventSink. When content is non-null, uploads
// to IContentStore before appending the event.
internal sealed class EventEmitter : IEventEmitter
{
    private readonly IEventSink _eventSink;
    private readonly IContentStore? _contentStore;
    private readonly Guid _runId;
    private readonly string _nodeId;
    private readonly string _nodeType;

    internal EventEmitter(IEventSink eventSink, IContentStore? contentStore, Guid runId, string nodeId, string nodeType)
    {
        _eventSink = eventSink;
        _contentStore = contentStore;
        _runId = runId;
        _nodeId = nodeId;
        _nodeType = nodeType;
    }

    public async ValueTask EmitAsync(string type, object? data, string? contentRef, ReadOnlyMemory<byte>? content, CancellationToken cancellationToken)
    {
        if (content is not null && contentRef is not null)
        {
            if (_contentStore is null)
                throw new InvalidOperationException("Content emitted without a configured content store.");

            await _contentStore.StoreAsync(contentRef, content.Value, cancellationToken);
        }

        EventEnvelope envelope = new(
            type: type,
            schemaVersion: EventEnvelope.CurrentSchemaVersion,
            timestamp: DateTimeOffset.UtcNow,
            runId: _runId,
            parentRunId: null,
            nodeId: _nodeId,
            nodeType: _nodeType,
            loopContext: null,
            seq: null,
            data: data ?? new { });

        await _eventSink.AppendAsync(envelope, cancellationToken);
    }
}