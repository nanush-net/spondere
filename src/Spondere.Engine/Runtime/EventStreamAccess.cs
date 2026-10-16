using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Core.Content;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Engine.Runtime;

/// <summary>Reads the run's event stream and resolves the content its events reference.</summary>
/// <remarks>
/// Run-scoped: the engine builds one instance per run, bound to the run's stream id. Events are read through
/// the event stream store and content through the content store.
/// </remarks>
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

    /// <summary>The stream id this access is bound to.</summary>
    public string StreamId { get; }

    /// <summary>Reads the stream's events in append order.</summary>
    /// <remarks>The stream is read in full and filtered in memory, so every call reads the whole stream.</remarks>
    /// <param name="streamId">Stream to read.</param>
    /// <param name="filter">Event filter, or null to read every event.</param>
    /// <param name="fromSeq">Lowest sequence number to return, inclusive. An event with no sequence number is skipped.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Matching events in append order. Empty when no event matches. Never null.</returns>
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

    /// <summary>Resolves a content reference to its stored bytes.</summary>
    /// <param name="contentRef">Content reference to resolve.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stored bytes, or null when the reference is not present.</returns>
    public async Task<ReadOnlyMemory<byte>?> GetContentAsync(
        string contentRef, CancellationToken cancellationToken = default)
    {
        return await _contentStore.GetAsync(contentRef, cancellationToken);
    }

    /// <summary>Reports whether an event passes a filter.</summary>
    /// <remarks>
    /// A null filter passes every event. Values inside one field combine with OR, and set fields combine with
    /// AND. An event with no node type never matches a non-null node-type filter.
    /// </remarks>
    /// <param name="envelope">The event to test.</param>
    /// <param name="filter">The filter, or null to pass every event.</param>
    /// <returns>True when the event matches; false otherwise.</returns>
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
