using Spondere.Abstractions.Content;

namespace Spondere.Abstractions.Events;

/// <summary>One event as recorded on a run's stream.</summary>
/// <remarks>
/// The envelope carries the event's identity, its position on the stream, and the payload. Payload fields
/// are opaque to the engine: a node emits whatever data its event type defines.
/// </remarks>
public sealed record EventEnvelope
{
    /// <summary>The event's type name.</summary>
    /// <value>A structural type name from <see cref="StructuralEventTypes"/>, a semantic type name from <see cref="SemanticEventTypes"/>, or a name a node declares for itself.</value>
    public string Type { get; }

    /// <summary>The schema version of the event's payload.</summary>
    /// <value>Set by the emitter. Current emitters write <see cref="CurrentSchemaVersion"/>.</value>
    public int SchemaVersion { get; }

    /// <summary>The time the event was recorded.</summary>
    public DateTimeOffset Timestamp { get; }

    /// <summary>The run the event belongs to.</summary>
    /// <value>The run id, or null for an event that is not scoped to a run.</value>
    public Guid? RunId { get; }

    /// <summary>The parent run the event belongs to.</summary>
    /// <value>The parent run id, or null for a top-level run.</value>
    public Guid? ParentRunId { get; }

    /// <summary>The node the event belongs to.</summary>
    /// <value>The node id, or null for a run-level event.</value>
    public string? NodeId { get; }

    /// <summary>The node type the event belongs to.</summary>
    /// <value>The node type name, or null for a run-level event. An event with no node type never matches a node-type filter.</value>
    public string? NodeType { get; }

    /// <summary>The nested loop context the event was emitted in.</summary>
    /// <value>The enclosing loop iterations outermost first, or null outside a loop.</value>
    public IReadOnlyList<LoopContextEntry>? LoopContext { get; }

    /// <summary>The event's position on the stream.</summary>
    /// <value>The sequence number, or null before the stream assigns one. Events are ordered by this value.</value>
    public long? Seq { get; }

    /// <summary>The event's payload.</summary>
    /// <value>The payload object, or null when the event carries none.</value>
    public object? Data { get; }

    /// <summary>The content the event carries.</summary>
    /// <remarks>
    /// Each entry names content in the content store, which is content-addressed, so the reference is the
    /// pointer and the bytes live elsewhere. Bytes stay off the tape (D-ES-009): each entry carries its
    /// reference, media type, and file format only. An event that carries no content has null.
    /// </remarks>
    /// <value>A list of typed content references, or null when the event carries no content.</value>
    public IReadOnlyList<ContentInfo>? ContentInfos { get; }

    /// <summary>Creates an event envelope.</summary>
    /// <param name="type">Event type name.</param>
    /// <param name="schemaVersion">Schema version of the payload.</param>
    /// <param name="timestamp">Time the event was recorded.</param>
    /// <param name="runId">Run the event belongs to, or null.</param>
    /// <param name="parentRunId">Parent run the event belongs to, or null.</param>
    /// <param name="nodeId">Node the event belongs to, or null.</param>
    /// <param name="nodeType">Node type the event belongs to, or null.</param>
    /// <param name="loopContext">Nested loop context, or null.</param>
    /// <param name="seq">Position on the stream, or null.</param>
    /// <param name="data">Event payload, or null.</param>
    /// <param name="contentInfos">Content the event carries, or null.</param>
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
        object? data,
        IReadOnlyList<ContentInfo>? contentInfos)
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
        ContentInfos = contentInfos;
    }

    /// <summary>The schema version current emitters write.</summary>
    public const int CurrentSchemaVersion = 1;
}
