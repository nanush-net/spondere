using Spondere.Abstractions.Events;
using Spondere.Client.Events;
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
            EventEnvelope? envelope = Deserialize(lines[index], streamId);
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
    /// <param name="streamId">Id of the stream the line came from. Passed through to the skip warning.</param>
    /// <returns>The event, or null when the line does not deserialize. An unparsable line is skipped.</returns>
    private EventEnvelope? Deserialize(string line, string streamId) =>
        TapeLineReader.Read(line, streamId, _logger);

    /// <summary>Reports whether an event satisfies every condition.</summary>
    /// <param name="criteria">The conditions to satisfy.</param>
    /// <param name="envelope">The event to test.</param>
    /// <returns>True when the event satisfies every condition; false otherwise.</returns>
    private static bool Matches(TapeSearchCriteria criteria, EventEnvelope envelope)
    {
        if (!ContainsAny(envelope.Type, criteria.EventTypes))
            return false;

        if (!ContainsAny(envelope.NodeType, criteria.NodeTypes))
            return false;

        // A node filter that resolved to no node matches nothing, which the empty list gives without a special case.
        if (criteria.NodeIds is not null && (envelope.NodeId is null || !criteria.NodeIds.Contains(envelope.NodeId)))
            return false;

        if (criteria.SeqRanges is not null && !MatchesSeqRange(envelope.Seq, criteria.SeqRanges))
            return false;

        if (criteria.FromUtc is not null && envelope.Timestamp < criteria.FromUtc.Value)
            return false;

        if (criteria.ToUtc is not null && envelope.Timestamp >= criteria.ToUtc.Value)
            return false;

        return true;
    }

    /// <summary>Reports whether an event's sequence falls inside any of the ranges.</summary>
    /// <remarks>An event the stream has not numbered satisfies no range.</remarks>
    /// <param name="seq">The event's sequence number, or null.</param>
    /// <param name="ranges">The ranges to test against.</param>
    /// <returns>True when the seq is inside at least one range; false otherwise.</returns>
    private static bool MatchesSeqRange(long? seq, IReadOnlyList<SeqRange> ranges)
    {
        if (seq is null)
            return false;

        foreach (SeqRange range in ranges)
        {
            if (seq.Value >= range.From && seq.Value <= range.To)
                return true;
        }

        return false;
    }

    /// <summary>Reports whether a value contains any of the substrings, ignoring case.</summary>
    /// <param name="value">The value to search, or null when the event carries none.</param>
    /// <param name="substrings">The substrings to find, or null for no condition, which matches any value including none.</param>
    /// <returns>True when no substring was asked for, or when the value contains at least one of them. False when substrings were asked for and the value is absent.</returns>
    private static bool ContainsAny(string? value, IReadOnlyList<string>? substrings)
    {
        if (substrings is null)
            return true;

        if (value is null)
            return false;

        foreach (string substring in substrings)
        {
            if (value.Contains(substring, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
