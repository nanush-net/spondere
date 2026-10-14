namespace Spondere.Abstractions.Events;

public sealed record EventEnvelope
{
    public string Type { get; }

    public int SchemaVersion { get; }

    public DateTimeOffset Timestamp { get; }

    public Guid? RunId { get; }

    public Guid? ParentRunId { get; }

    public string? NodeId { get; }

    public string? NodeType { get; }

    public IReadOnlyList<LoopContextEntry>? LoopContext { get; }

    public long? Seq { get; }

    public object? Data { get; }

    public EventEnvelope(
        string type,
        int schemaVersion,
        DateTimeOffset timestamp,
        Guid? runId,
        Guid? parentRunId,
        string? nodeId,
        string? nodeType,
        IReadOnlyList<LoopContextEntry>? loopContext,
        long? seq,
        object? data)
    {
        Type = type;
        SchemaVersion = schemaVersion;
        Timestamp = timestamp;
        RunId = runId;
        ParentRunId = parentRunId;
        NodeId = nodeId;
        NodeType = nodeType;
        LoopContext = loopContext;
        Seq = seq;
        Data = data;
    }

    public const int CurrentSchemaVersion = 1;
}
