namespace Spondere.Abstractions.Inference;

// Conventional LlmContextItem type strings (D-GE-061). The extractor produces
// these; the adapter maps them to provider roles. The engine stays semantically
// blind (D-GE-008) - the type is a string the composition layer and the adapter
// agree on, not an engine concept. Unknown types are the adapter's to map or
// drop.
public static class LlmContextItemTypes
{
    public const string UserInput = "user_input";

    public const string AssistantResponse = "assistant_response";

    public const string Thinking = "thinking";

    public const string ToolCall = "tool_call";

    public const string ToolResult = "tool_result";
}
