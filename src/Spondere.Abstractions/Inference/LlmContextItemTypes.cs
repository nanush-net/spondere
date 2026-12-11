namespace Spondere.Abstractions.Inference;

/// <summary>The conventional item type strings for a context window item.</summary>
/// <remarks>
/// An extractor produces these values; an adapter maps them to provider roles. The type is a string the
/// extractor and the adapter agree on, not an engine concept. An adapter maps or drops an unknown type.
/// </remarks>
public static class LlmContextItemTypes
{
    /// <summary>The type for input the user supplied.</summary>
    public const string UserInput = "user_input";

    /// <summary>The type for the model's response.</summary>
    public const string AssistantResponse = "assistant_response";

    /// <summary>The type for the model's reasoning content.</summary>
    public const string Thinking = "thinking";

    /// <summary>The type for a requested tool call.</summary>
    public const string ToolCall = "tool_call";

    /// <summary>The type for a tool call's result.</summary>
    public const string ToolResult = "tool_result";

    /// <summary>The type for a replacement produced by superseding prior context.</summary>
    public const string SupersededContext = "superseded_context";
}
