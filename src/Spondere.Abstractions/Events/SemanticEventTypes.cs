namespace Spondere.Abstractions.Events;

// Platform semantic event type names (D-ES-016). Semantic events are node-emitted
// via IEventEmitter and are the node author's choice (D-GE-008) - the engine
// never enumerates or enforces them. This class collects the names Spondere's own
// built-in nodes emit and their consumers match on, so emitters and consumers
// share one source. A plugin node declares its own names under its own prefix.
//
// Sibling to StructuralEventTypes: structural names are engine-emitted, semantic
// names are node-emitted, and both live here on the plugin boundary so a node can
// name any event it may encounter on the tape.
public static class SemanticEventTypes
{
    public const string UserInputReceived = "Spondere.UserInputReceived";

    public const string InferenceStarted = "Spondere.InferenceStarted";

    public const string InferenceCompleted = "Spondere.InferenceCompleted";

    public const string InferencePartial = "Spondere.InferencePartial";

    public const string ThinkingStarted = "Spondere.ThinkingStarted";

    public const string ThinkingCompleted = "Spondere.ThinkingCompleted";

    public const string ThinkingPartial = "Spondere.ThinkingPartial";

    // Dormant: no tool nodes exist yet. Declared so the extractor's item mapping
    // has one source when tool call/result extraction lands.
    public const string ToolCallRequested = "Spondere.ToolCallRequested";

    public const string ToolCallCompleted = "Spondere.ToolCallCompleted";
}
