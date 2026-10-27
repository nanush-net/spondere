namespace Spondere.Abstractions.Events;

/// <summary>The payload field names Spondere's built-in nodes and projection definitions share.</summary>
/// <remarks>
/// Semantic events carry a data payload whose field names are agreed between the emitter (a node) and the
/// consumer (a projection reducer rule or an extractor's <c>MapItem</c>). This class collects those names so
/// both sides share one source, preventing drift between emit and consume.
/// Sibling to <see cref="SemanticEventTypes"/>: event type names identify the event; data field names identify
/// the fields inside the event's payload.
/// </remarks>
public static class EventDataFields
{
    /// <summary>The content reference field on a content-bearing event's payload.</summary>
    public const string ContentRef = "content_ref";

    /// <summary>The variable id field on a variable event's payload.</summary>
    /// <remarks>
    /// Carries the id of the variable declaration the node referenced. The read's event filter matches by event
    /// type only, so the id selects the write inside the scan, and a rename of the variable leaves the match
    /// intact.
    /// </remarks>
    public const string VariableId = "variable_id";

    /// <summary>The variable name field on a variable event's payload.</summary>
    /// <remarks>
    /// Carries the variable's name at the moment of the write, so the stream reads without resolving ids. The
    /// name is a snapshot, not the key: a rename does not rewrite events already recorded.
    /// </remarks>
    public const string VariableName = "variable_name";

    /// <summary>The write's sequence number field on a variable read event's payload.</summary>
    /// <remarks>
    /// Carries the position on the stream of the write that was read, so a reader's record names exactly which
    /// write it observed. Null when the stream assigned no sequence number to that write.
    /// </remarks>
    public const string VariableSeq = "variable_seq";

    /// <summary>The trigger key field on a trigger event's payload.</summary>
    /// <remarks>
    /// Carries the semantic key from the control that activated the trigger (see
    /// <see cref="Spondere.Abstractions.Projections.ProjectionControlDescriptor.TriggerKey"/>).
    /// Absent when the trigger was not activated by a control.
    /// </remarks>
    public const string TriggerKey = "trigger_key";
}