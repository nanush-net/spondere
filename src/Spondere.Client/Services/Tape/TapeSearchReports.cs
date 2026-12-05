using Spondere.Client.Projections;

namespace Spondere.Client.Services.Tape;

/// <summary>What a tape query matches.</summary>
/// <remarks>The times are absolute instants. The caller resolves the reader's local selection before sending it.</remarks>
public sealed record TapeSearchCriteria
{
    /// <summary>Substring of the event type to match.</summary>
    /// <value>The substring, or null to match every type.</value>
    public string? EventType { get; }

    /// <summary>The node ids the event's node must be one of.</summary>
    /// <value>The ids, or null to match every node. An empty list matches nothing.</value>
    public IReadOnlyList<string>? NodeIds { get; }

    /// <summary>Substring of the node type to match.</summary>
    /// <value>The substring, or null to match every type. An event carrying no node type matches only a null.</value>
    public string? NodeType { get; }

    /// <summary>The instant the window opens.</summary>
    /// <value>The inclusive lower bound, or null for no lower bound.</value>
    public DateTimeOffset? FromUtc { get; }

    /// <summary>The instant the window closes.</summary>
    /// <value>The exclusive upper bound, or null for no upper bound.</value>
    public DateTimeOffset? ToUtc { get; }

    /// <summary>Creates a set of match conditions.</summary>
    /// <param name="eventType">Substring of the event type, or null.</param>
    /// <param name="nodeIds">The node ids to match, or null.</param>
    /// <param name="nodeType">Substring of the node type, or null.</param>
    /// <param name="fromUtc">Inclusive lower bound, or null.</param>
    /// <param name="toUtc">Exclusive upper bound, or null.</param>
    public TapeSearchCriteria(
        string? eventType,
        IReadOnlyList<string>? nodeIds,
        string? nodeType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc)
    {
        EventType = eventType;
        NodeIds = nodeIds;
        NodeType = nodeType;
        FromUtc = fromUtc;
        ToUtc = toUtc;
    }
}

/// <summary>One query over a stream's tape.</summary>
public sealed record TapeSearchQuery
{
    /// <summary>The conditions the events must satisfy.</summary>
    /// <value>The criteria. Never null.</value>
    public TapeSearchCriteria Criteria { get; }

    /// <summary>The sequence number to search after.</summary>
    /// <value>Null to search the whole tape. A sequence number to search only the events written after it.</value>
    public long? AfterSeq { get; }

    /// <summary>The most matches to return.</summary>
    /// <value>Must be at least 1.</value>
    public int Limit { get; }

    /// <summary>Creates a tape query.</summary>
    /// <param name="criteria">The conditions the events must satisfy.</param>
    /// <param name="afterSeq">The sequence number to search after, or null for the whole tape.</param>
    /// <param name="limit">The most matches to return.</param>
    public TapeSearchQuery(TapeSearchCriteria criteria, long? afterSeq, int limit)
    {
        Criteria = criteria;
        AfterSeq = afterSeq;
        Limit = limit;
    }
}

/// <summary>What a tape query found.</summary>
public sealed record TapeSearchResult
{
    /// <summary>The matching events, as rows.</summary>
    /// <value>The rows in tape order, oldest first. Never null.</value>
    public IReadOnlyList<CollectionItem> Matches { get; }

    /// <summary>The highest sequence number the read covered.</summary>
    /// <value>The tape's tip, or the sequence the query started from when nothing followed it.</value>
    public long TipSeq { get; }

    /// <summary>Whether older events were left unread.</summary>
    /// <value>True when the query reached <see cref="TapeSearchQuery.Limit"/> with events still unread, so older matches may exist beyond those returned.</value>
    public bool Truncated { get; }

    /// <summary>Creates a query result.</summary>
    /// <param name="matches">The matching events in tape order.</param>
    /// <param name="tipSeq">The highest sequence number the read covered.</param>
    /// <param name="truncated">Whether older events were left unread.</param>
    public TapeSearchResult(IReadOnlyList<CollectionItem> matches, long tipSeq, bool truncated)
    {
        Matches = matches;
        TipSeq = tipSeq;
        Truncated = truncated;
    }
}
