namespace Spondere.Abstractions.Events;

/// <summary>The semantic event type names Spondere's built-in nodes emit.</summary>
/// <remarks>
/// Semantic events are node-emitted and are the node author's choice; the engine never enumerates or
/// enforces them. This class collects the names the built-in nodes emit and their consumers match on, so
/// emitters and consumers share one source. Each event's display description lives here too, keyed by its
/// name, so a node's descriptor entry references the event instead of restating its text.
/// </remarks>
public static class SemanticEventTypes
{
    /// <summary>Emitted when trigger input enters the graph.</summary>
    public const string TriggerInputReceived = "Spondere.TriggerInputReceived";

    /// <summary>Emitted when the run-completion pre-terminal trigger fires.</summary>
    /// <remarks>The engine fires the pre-terminal trigger nodes just before the completion terminal event; the node emits this as it runs.</remarks>
    public const string PreRunCompleteTriggered = "Spondere.PreRunCompleteTriggered";

    /// <summary>Emitted when the run-abort pre-terminal trigger fires.</summary>
    /// <remarks>The engine fires the pre-terminal trigger nodes just before the abort terminal event; the node emits this as it runs.</remarks>
    public const string PreRunAbortTriggered = "Spondere.PreRunAbortTriggered";

    /// <summary>Emitted before inference is dispatched.</summary>
    public const string InferenceStarted = "Spondere.InferenceStarted";

    /// <summary>Emitted when inference completes. Carries the response content reference.</summary>
    public const string InferenceCompleted = "Spondere.InferenceCompleted";

    /// <summary>Emitted when text content complete. Carries the text content reference.</summary>
    public const string InferenceContent = "Spondere.InferenceContent";

    /// <summary>Emitted when a thinking trace is complete. Carries the reasoning content reference.</summary>
    public const string ThinkingContent = "Spondere.ThinkingContent";

    /// <summary>Emitted with the response content that streamed before an abort or a failure.</summary>
    public const string InferencePartial = "Spondere.InferencePartial";

    /// <summary>Emitted with the thinking content that streamed before an abort or a failure.</summary>
    public const string ThinkingPartial = "Spondere.ThinkingPartial";

    /// <summary>Emitted when the provider returns encrypted reasoning for a completed pass.</summary>
    /// <remarks>Carries the provider-encrypted reasoning blob as content. It is never shown to the user; it is replayed to the provider on later turns so the model can see its own prior reasoning. The blob is stored in the content store like any other content.</remarks>
    public const string ThinkingEncrypted = "Spondere.ThinkingEncrypted";

    /// <summary>Emitted when a variable node writes a named value.</summary>
    /// <remarks>Carries the variable name and the written value's content reference. A later write of the same name supersedes it.</remarks>
    public const string VariableWritten = "Spondere.VariableWritten";

    /// <summary>Emitted when a variable node reads a named value.</summary>
    /// <remarks>Carries the variable name, the sequence number of the write that was read, and the content reference that was read.</remarks>
    public const string VariableRead = "Spondere.VariableRead";

    /// <summary>Emitted when content is superseded in the context window.</summary>
    /// <remarks>Carries the replacements, removals, part-removals, and errors of one supersede operation. The tape is unchanged; the extractor applies the operations while walking.</remarks>
    public const string ContentSuperseded = "Spondere.ContentSuperseded";

    /// <summary>Emitted when an instruction turn is recorded to the tape.</summary>
    /// <remarks>Carries the content reference of the instruction. The instruction becomes a user-role window item on the builds that follow.</remarks>
    public const string InstructionInserted = "Spondere.InstructionInserted";

    /// <summary>Emitted when an ephemeral instruction turn is inserted into the context window.</summary>
    /// <remarks>Carries the content reference of the instruction. The ephemeral instruction never becomes a window item.</remarks>
    public const string EphemeralInstructionInserted = "Spondere.EphemeralInstructionInserted";

    /// <summary>Emitted when the context extractor skips an operation it cannot apply.</summary>
    /// <remarks>Carries the reason as content; a walk that skips an operation records the issue and continues.</remarks>
    public const string ContextExtractionIssue = "Spondere.ContextExtractionIssue";

    /// <summary>Emitted when the truncation thresholds are evaluated against the context window.</summary>
    /// <remarks>Carries the token estimate, both thresholds, the image count, and both outcomes.</remarks>
    public const string ContextThresholdsEvaluated = "Spondere.ContextThresholdsEvaluated";

    /// <summary>Emitted when the compaction targeting selects the seqs to replace with a summary.</summary>
    /// <remarks>Carries the window size, the target, the targeted seqs and their count. Emitted only when a directive is produced.</remarks>
    public const string ContextSupersedeTargeted = "Spondere.ContextSupersedeTargeted";

    /// <summary>Emitted when a context strategy reduces the window.</summary>
    /// <remarks>Carries the reduction method, the target, the measured size, the estimated share of that size, and what was dropped.</remarks>
    public const string ContextReduced = "Spondere.ContextReduced";

    /// <summary>Emitted when the gate completes the evaluation of a tool call request.</summary>
    public const string GateCompleted = "Spondere.GateCompleted";

    /// <summary>Emitted when a tool is held for supervision approval.</summary>
    public const string GateHeld =  "Spondere.GateHold";

    /// <summary>Emitted when a tool call is requested by the LLM.</summary>
    public const string ToolCallRequested = "Spondere.ToolCallRequested";

    /// <summary>Emitted when a tool call completes.</summary>
    public const string ToolCallCompleted = "Spondere.ToolCallCompleted";

    /// <summary>Emitted when a node evaluates a boolean condition.</summary>
    /// <remarks>The activation gate carries the flag that was evaluated and whether the activation passed or was blocked; boolean logic nodes carry the statement as evaluated and the boolean outcome.</remarks>
    public const string ConditionEvaluated = "Spondere.ConditionEvaluated";

    /// <summary>Emitted when a boolean constant emits its flag.</summary>
    /// <remarks>Carries the flag the constant emitted.</remarks>
    public const string BoolConstantEmitted = "Spondere.BoolConstantEmitted";

    /// <summary>The built-in events' display descriptions, keyed by type name.</summary>
    /// <value>One entry per event this class names. A node's descriptor takes its entry through <see cref="Describe"/>, so an event's name and description have one source. Never null.</value>
    public static IReadOnlyDictionary<string, string> Descriptions { get; } = new Dictionary<string, string>
    {
        [TriggerInputReceived] = "Trigger input entered the graph.",
        [PreRunCompleteTriggered] = "The run is about to complete; the pre-terminal trigger fired.",
        [PreRunAbortTriggered] = "The run is about to abort; the pre-terminal trigger fired.",
        [InferenceStarted] = "Inference is being dispatched.",
        [InferenceCompleted] = "Inference completed",
        [InferenceContent] = "Inference content completed; carries the response content.",
        [ThinkingContent] = "Thinking trace completed; carries the reasoning content.",
        [InferencePartial] = "Response content that streamed before an abort or a failure.",
        [ThinkingPartial] = "Thinking content that streamed before an abort or a failure.",
        [ThinkingEncrypted] = "Encrypted reasoning from the provider; stored for replay, never shown.",
        [VariableWritten] = "A named variable was written; carries the value's content.",
        [VariableRead] = "A named variable was read; carries the write's sequence number and content.",
        [ContentSuperseded] = "Content was superseded in the context window; carries the replacements, removals, part-removals, and errors of the operation.",
        [InstructionInserted] = "An instruction turn was recorded to the tape; it enters the context window as a user-role item.",
        [EphemeralInstructionInserted] = "An ephemeral instruction turn was inserted into the context window; it never enters the window.",
        [ContextExtractionIssue] = "The context extractor skipped an operation it could not apply; carries the reason as content.",
        [ContextThresholdsEvaluated] = "The token and image thresholds were evaluated against the context window; carries the estimate, the thresholds, and both outcomes.",
        [ContextSupersedeTargeted] = "The compaction targeting selected the seqs to replace with a summary; carries the window size, the target, and the targeted seqs.",
        [ContextReduced] = "A context strategy reduced the window; carries the method, the target, the measured size, the estimated share, and what was dropped.",
        [ToolCallRequested] = "A tool call was requested.",
        [ToolCallCompleted] = "A tool call completed.",
        [ConditionEvaluated] = "A boolean condition was evaluated; the activation gate passed or blocked, a boolean logic node carries the outcome.",
        [BoolConstantEmitted] = "A boolean constant emitted its flag.",
    };

    /// <summary>Builds the descriptor entry for one built-in event.</summary>
    /// <remarks>A node's descriptor takes its entries here rather than restating the description text, so each event's name and description have one source.</remarks>
    /// <param name="type">The event's type name, one of this class's constants.</param>
    /// <returns>The entry the node's descriptor declares.</returns>
    /// <exception cref="KeyNotFoundException">The type name has no description entry.</exception>
    public static NodeEventDescriptor Describe(string type) => new(type, Descriptions[type]);
}
