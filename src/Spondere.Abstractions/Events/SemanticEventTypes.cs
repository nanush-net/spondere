namespace Spondere.Abstractions.Events;

/// <summary>The semantic event type names Spondere's built-in nodes emit.</summary>
/// <remarks>
/// Semantic events are node-emitted and are the node author's choice; the engine never enumerates or
/// enforces them. This class collects the names the built-in nodes emit and their consumers match on, so
/// emitters and consumers share one source. A node declares its own names under its own prefix.
/// Sibling to <see cref="StructuralEventTypes"/>: structural names are engine-emitted, semantic names are
/// node-emitted.
/// </remarks>
public static class SemanticEventTypes
{
    /// <summary>Emitted when trigger input enters the graph.</summary>
    public const string TriggerInputReceived = "Spondere.TriggerInputReceived";

    /// <summary>Emitted before inference is dispatched.</summary>
    public const string InferenceStarted = "Spondere.InferenceStarted";

    /// <summary>Emitted when inference completes. Carries the response content reference.</summary>
    public const string InferenceCompleted = "Spondere.InferenceCompleted";

    /// <summary>Emitted with the response content that streamed before an abort or a failure.</summary>
    public const string InferencePartial = "Spondere.InferencePartial";

    /// <summary>Emitted when a thinking trace starts streaming.</summary>
    public const string ThinkingStarted = "Spondere.ThinkingStarted";

    /// <summary>Emitted when a thinking trace is complete. Carries the reasoning content reference.</summary>
    public const string ThinkingCompleted = "Spondere.ThinkingCompleted";

    /// <summary>Emitted with the thinking content that streamed before an abort or a failure.</summary>
    public const string ThinkingPartial = "Spondere.ThinkingPartial";

    /// <summary>Emitted when a variable node writes a named value.</summary>
    /// <remarks>Carries the variable name and the written value's content reference. A later write of the same name supersedes it.</remarks>
    public const string VariableWritten = "Spondere.VariableWritten";

    /// <summary>Emitted when a variable node reads a named value.</summary>
    /// <remarks>Carries the variable name, the sequence number of the write that was read, and the content reference that was read.</remarks>
    public const string VariableRead = "Spondere.VariableRead";

    /// <summary>Emitted when a tool call is requested.</summary>
    /// <remarks>Dormant: no tool nodes exist yet. Declared so the extractor's item mapping has one source when tool extraction lands.</remarks>
    public const string ToolCallRequested = "Spondere.ToolCallRequested";

    /// <summary>Emitted when a tool call completes.</summary>
    /// <remarks>Dormant: no tool nodes exist yet. Declared so the extractor's item mapping has one source when tool extraction lands.</remarks>
    public const string ToolCallCompleted = "Spondere.ToolCallCompleted";
}
