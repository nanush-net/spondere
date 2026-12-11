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

    /// <summary>The terminal status field on a node-completed event's payload.</summary>
    /// <remarks>
    /// Carries the node's outcome, written by the engine as its node-completed payload record. A projection
    /// rule reads it to select the failed nodes, so the writer's typed field and the reader's payload name
    /// share this one source.
    /// </remarks>
    public const string Status = "status";
    
    public const string Reason = "reason";

    public const string OldValue = "old_value";
    public const string NewValue = "new_value";
    public const string ConfigKey = "config_key";
    public const string Source = "source";

    /// <summary>The tool call id field on a tool call event's payload.</summary>
    /// <remarks>Correlates a tool call request with its completion across the LlmNode and the ToolCallNode.</remarks>
    public const string ToolCallId = "tool_call_id";

    /// <summary>The tool name field on a tool call event's payload.</summary>
    public const string ToolName = "tool_name";

    /// <summary>The outcome field on events that report the result of a decision.</summary>
    /// <remarks>On a tool call completed event, carries the ToolCallOutcome enum name as a string (Succeeded, Failed, EndRun). On a condition event, carries <c>passed</c> or <c>blocked</c> for the activation gate, or <c>true</c>/<c>false</c> for a boolean logic node.</remarks>
    public const string Outcome = "outcome";

    /// <summary>The statement field on a boolean logic node's condition event.</summary>
    /// <remarks>Carries the statement as it was evaluated, with negations marked inline, e.g. <c>!true || false</c>.</remarks>
    public const string Statement = "statement";

    /// <summary>The condition flag field on a condition event's payload.</summary>
    /// <remarks>Carries the boolean the condition node evaluated.</remarks>
    public const string Condition = "condition";

    /// <summary>The flag field on a constant event's payload.</summary>
    /// <remarks>Carries the boolean a constant node emitted.</remarks>
    public const string Value = "value";

    /// <summary>The restriction field on a tool policy changed event's payload.</summary>
    /// <remarks>Carries the restriction to apply, or null to remove the stream's narrowing for the tool.</remarks>
    public const string Restriction = "restriction";

    /// <summary>The input token count field on an inference completed event's payload.</summary>
    /// <remarks>Null when the provider returns no usage data.</remarks>
    public const string InputTokens = "input_tokens";

    /// <summary>The output token count field on an inference completed event's payload.</summary>
    /// <remarks>Null when the provider returns no usage data.</remarks>
    public const string OutputTokens = "output_tokens";

    /// <summary>The cached input token count field on an inference completed event's payload.</summary>
    /// <remarks>Null when the provider returns no usage data or reports no cached tokens.</remarks>
    public const string CachedInputTokens = "cached_input_tokens";

    /// <summary>The kind field on a context extraction issue event's payload.</summary>
    /// <remarks>Names the failed operation, e.g. <c>invalid_range</c>, <c>content_not_found</c>, <c>missing_content_ref</c>, or <c>unreadable_payload</c>.</remarks>
    public const string IssueKind = "issue_kind";
}
