namespace Spondere.Client.Projections;

// Cache file format for projection state cache (D-ES-018).
// File: {eventStreamId}.{projection_name}.cache.json
// state and last_seq must be consistent - atomic writes required.
internal sealed record CacheData
{
    public string EventStreamId { get; }

    public long LastSeq { get; }

    public string ProjectionConfigHash { get; }

    // Serialized projection state (value slots + collection slots).
    public string SerializedState { get; }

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