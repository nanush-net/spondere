namespace Spondere.Client.Projections;

/// <summary>One projection cache file's contents.</summary>
/// <remarks>
/// The file is named for the event stream and the projection. The state and the last sequence number must agree,
/// which is why the file is written atomically.
/// </remarks>
internal sealed record CacheData
{
    /// <summary>The id of the event stream the cache belongs to.</summary>
    public string EventStreamId { get; }

    /// <summary>The sequence number the cached state was built through.</summary>
    public long LastSeq { get; }

    /// <summary>The hash of the definition the state was built from.</summary>
    public string ProjectionConfigHash { get; }

    /// <summary>The serialized projection state.</summary>
    /// <value>Holds the value slots and the collection slots.</value>
    public string SerializedState { get; }

    /// <summary>Creates cache data.</summary>
    /// <param name="eventStreamId">Id of the event stream the cache belongs to.</param>
    /// <param name="lastSeq">Sequence number the cached state was built through.</param>
    /// <param name="projectionConfigHash">Hash of the definition the state was built from.</param>
    /// <param name="serializedState">The serialized projection state.</param>
    public CacheData(
        string eventStreamId,
        long lastSeq,
        string projectionConfigHash,
        string serializedState)
    {
        EventStreamId = eventStreamId;
        LastSeq = lastSeq;
        ProjectionConfigHash = projectionConfigHash;
        SerializedState = serializedState;
    }
}
