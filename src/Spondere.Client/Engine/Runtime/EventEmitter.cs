using System.Text;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Core.Content;
using Spondere.Core.Events;

namespace Spondere.Client.Engine.Runtime;

/// <summary>Emits a node's semantic events onto the run's stream.</summary>
/// <remarks>
/// Wraps each event in an envelope carrying the run and node identity, then appends it to the event sink.
/// When content entries are supplied, each entry's content bytes are stored in the content store before the
/// event is appended, and the entries' references and type metadata ride the envelope as the event's content
/// pointers. Pass storeContent: false to attach the references without storing (the content is already in the store).
/// Every event carries the node's loop context, so a node's semantic events are stamped exactly as its
/// structural events are.
/// </remarks>
internal sealed class EventEmitter : IEventEmitter
{
    private readonly IEventSink _eventSink;
    private readonly IContentStore? _contentStore;
    private readonly Guid _runId;
    private readonly string _nodeId;
    private readonly string _nodeType;
    private readonly IReadOnlyList<LoopContextEntry>? _loopContext;

    internal EventEmitter(
        IEventSink eventSink,
        IContentStore? contentStore,
        Guid runId,
        string nodeId,
        string nodeType,
        IReadOnlyList<LoopContextEntry>? loopContext)
    {
        _eventSink = eventSink;
        _contentStore = contentStore;
        _runId = runId;
        _nodeId = nodeId;
        _nodeType = nodeType;
        _loopContext = loopContext;
    }

    /// <summary>Appends one event to the run's stream, storing each content entry first when supplied.</summary>
    /// <param name="type">Event type name.</param>
    /// <param name="data">Event payload, or null.</param>
    /// <param name="contentEntries">Content entries to attach, or null.</param>
    /// <param name="cancellationToken">Cancels the emission.</param>
    /// <param name="storeContent">True to store each entry's content before the event is appended; false to attach the references only (the content is already in the store).</param>
    /// <exception cref="InvalidOperationException">Content is emitted without a configured content store while <paramref name="storeContent"/> is true.</exception>
    public async ValueTask EmitAsync(string type, object? data, IReadOnlyList<ContentEntry>? contentEntries, CancellationToken cancellationToken, bool storeContent = true)
    {
        List<ContentInfo>? contentInfos = null;

        IContentStore? contentStore = _contentStore;

        if (contentEntries is not null && contentEntries.Count > 0)
        {
            if (storeContent && contentStore is null)
                throw new InvalidOperationException("Content emitted without a configured content store.");

            contentInfos = new List<ContentInfo>(contentEntries.Count);

            foreach (ContentEntry entry in contentEntries)
            {
                if (storeContent)
                {
                    if (entry.Text is null && entry.Bytes is null)
                        throw new InvalidOperationException("Content entry carries no payload; pass storeContent: false to reference already-stored content.");

                    ReadOnlyMemory<byte> bytes = entry.Text is not null
                        ? Encoding.UTF8.GetBytes(entry.Text)
                        : entry.Bytes!.Value;

                    await contentStore!.StoreAsync(entry.ContentInfo.ContentRef, bytes, cancellationToken);
                }

                contentInfos.Add(entry.ContentInfo);
            }
        }

        EventEnvelope envelope = new(
            type: type,
            schemaVersion: EventEnvelope.CurrentSchemaVersion,
            timestamp: DateTimeOffset.UtcNow,
            runId: _runId,
            parentRunId: null,
            nodeId: _nodeId,
            nodeType: _nodeType,
            loopContext: _loopContext,
            seq: null,
            data: data ?? new { },
            contentInfos: contentInfos);

        await _eventSink.AppendAsync(envelope, cancellationToken);
    }
}
