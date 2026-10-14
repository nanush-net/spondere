using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Core.Content;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Engine.Runtime;

// Engine-side provider of the stream-access capability (D-GE-064). Run-scoped:
// one instance per run, created by the registered factory at run start, bound
// to the run's stream id. Reads the tape via IEventStreamStore, content via
// IContentStore. First consumer: the extractor (D-GE-062).
internal sealed class EventStreamAccess : IEventStreamAccess
{
    private readonly IEventStreamStore _eventStreamStore;
    private readonly IContentStore _contentStore;

    internal EventStreamAccess(string streamId, IEventStreamStore eventStreamStore, IContentStore contentStore)
    {
        StreamId = streamId;
        _eventStreamStore = eventStreamStore;
        _contentStore = contentStore;
    }

    public string StreamId { get; }

    public async Task<IReadOnlyList<EventEnvelope>> ReadEventsAsync(
        string streamId,
        EventFilter? filter,
        int fromSeq = 0,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> lines = await _eventStreamStore.ReadAllAsync(streamId, cancellationToken);

        List<EventEnvelope> events = [];
        foreach (string line in lines)
        {
            EventEnvelope? envelope = JsonSerializer.Deserialize<EventEnvelope>(line, SpondereJson.Options);
            if (envelope is null)
                continue;

            if ((envelope.Seq ?? 0) < fromSeq)
                continue;

            if (!MatchesFilter(envelope, filter))
                continue;

            events.Add(envelope);
        }

        return events;
    }

    public async Task<ReadOnlyMemory<byte>?> GetContentAsync(
        string contentRef, CancellationToken cancellationToken = default)
    {
        return await _contentStore.GetAsync(contentRef, cancellationToken);
    }

    // Null filter reads all. Both fields optional; a set field matches any of
    // its values (OR within a field); set fields AND together.
    private static bool MatchesFilter(EventEnvelope envelope, EventFilter? filter)
    {
        if (filter is null)
            return true;

        if (filter.EventTypes is { } eventTypes && !eventTypes.Contains(envelope.Type))
            return false;

        if (filter.NodeTypes is { } nodeTypes
            && (envelope.NodeType is null || !nodeTypes.Contains(envelope.NodeType)))
            return false;

        return true;
    }
}
