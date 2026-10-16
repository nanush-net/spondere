using Spondere.Abstractions.Events;
using Spondere.Core.Content;
using Spondere.Core.Events;

namespace Spondere.Engine.Runtime;

/// <summary>Emits a node's semantic events onto the run's stream.</summary>
/// <remarks>
/// Wraps each event in an envelope carrying the run and node identity, then appends it to the event sink.
/// When content is supplied alongside its reference, the content is stored before the event is appended.
/// </remarks>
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

    /// <summary>Appends one event to the run's stream, storing its content first when supplied.</summary>
    /// <param name="type">Event type name.</param>
    /// <param name="data">Event payload, or null.</param>
    /// <param name="contentRef">Reference for the event's content, or null.</param>
    /// <param name="content">Content bytes to store, or null.</param>
    /// <param name="cancellationToken">Cancels the emission.</param>
    /// <exception cref="InvalidOperationException">Content is emitted without a configured content store.</exception>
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
