using System.Text.Json;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Projections;
using Spondere.Core.Events;

namespace Spondere.Client.Services.Tape;

/// <summary>Answers queries over a stream's tape.</summary>
/// <remarks>Reads the tape through the event stream store, the same seam the projection rebuild reads it through.</remarks>
public sealed class TapeQueryService
{
    private readonly IEventStreamStore _eventStreamStore;
    private readonly ILogger<TapeQueryService> _logger;

    internal TapeQueryService(
        IEventStreamStore eventStreamStore,
        ILogger<TapeQueryService> logger)
    {
        _eventStreamStore = eventStreamStore;
        _logger = logger;
    }

    /// <summary>Searches a stream's tape.</summary>
    /// <param name="streamId">Id of the stream whose tape to search.</param>
    /// <param name="query">The conditions, the starting sequence number, and the match limit.</param>
    /// <param name="cancellationToken">Cancels the tape read.</param>
    /// <returns>The matches in tape order, the sequence number read to, and whether older events were left unread. Never null.</returns>
    public async Task<TapeSearchResult> SearchAsync(
        string streamId,
        TapeSearchQuery query,
        CancellationToken cancellationToken)
    {
        if (query.Limit <= 0)
            return new TapeSearchResult([], query.AfterSeq ?? 0, truncated: false);

        long? afterSeq = query.AfterSeq;
        IReadOnlyList<string> lines = afterSeq is null
            ? await _eventStreamStore.ReadAllAsync(streamId, cancellationToken)
            : await _eventStreamStore.ReadAfterAsync(streamId, afterSeq.Value, cancellationToken);

        List<CollectionItem> matches = [];
        long tipSeq = afterSeq ?? 0;
        bool truncated = false;

        // Backwards, so the limit fills with the newest matches and the scan stops as soon as it is full.
        for (int index = lines.Count - 1; index >= 0; index--)
        {
            EventEnvelope? envelope = Deserialize(lines[index]);
            if (envelope is null)
                continue;

            if (envelope.Seq is not null && envelope.Seq.Value > tipSeq)
                tipSeq = envelope.Seq.Value;

            if (!Matches(query.Criteria, envelope))
                continue;

            matches.Add(EventRowFields.FromEnvelope(streamId, envelope));

            if (matches.Count >= query.Limit)
            {
                truncated = index > 0;
                break;
            }
        }

        matches.Reverse();

        _logger.LogDebug(
            "Tape query on stream {EventStreamId} from {AfterSeq} returned {MatchCount} matches to {TipSeq}{Truncated}",
            streamId,
            afterSeq,
            matches.Count,
            tipSeq,
            truncated ? " (older events unread)" : string.Empty);

        return new TapeSearchResult(matches, tipSeq, truncated);
    }

    /// <summary>Reads one of the store's lines into an event.</summary>
    /// <param name="line">The serialized event.</param>
    /// <returns>The event, or null when the line does not deserialize. An unparsable line is skipped.</returns>
    private static EventEnvelope? Deserialize(string line) =>
        JsonSerializer.Deserialize<EventEnvelope>(line, SpondereJson.Options);

    /// <summary>Reports whether an event satisfies every condition.</summary>
    /// <param name="criteria">The conditions to satisfy.</param>
    /// <param name="envelope">The event to test.</param>
    /// <returns>True when the event satisfies every condition; false otherwise.</returns>
    private static bool Matches(TapeSearchCriteria criteria, EventEnvelope envelope)
    {
        if (!Contains(envelope.Type, criteria.EventType))
            return false;

        if (!Contains(envelope.NodeType, criteria.NodeType))
            return false;

        // A node filter that resolved to no node matches nothing, which the empty list gives without a special case.
        if (criteria.NodeIds is not null && (envelope.NodeId is null || !criteria.NodeIds.Contains(envelope.NodeId)))
            return false;

        if (criteria.FromUtc is not null && envelope.Timestamp < criteria.FromUtc.Value)
            return false;

        if (criteria.ToUtc is not null && envelope.Timestamp >= criteria.ToUtc.Value)
            return false;

        return true;
    }

    /// <summary>Reports whether a value contains a substring, ignoring case.</summary>
    /// <param name="value">The value to search, or null when the event carries none.</param>
    /// <param name="substring">The substring to find, or null for no condition, which matches any value including none.</param>
    /// <returns>True when no substring was asked for, or when the value contains it. False when a substring was asked for and the value is absent.</returns>
    private static bool Contains(string? value, string? substring)
    {
        if (substring is null)
            return true;

        return value is not null && value.Contains(substring, StringComparison.OrdinalIgnoreCase);
    }
}
