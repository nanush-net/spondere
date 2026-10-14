namespace Spondere.Abstractions.Types;

// Single source of truth for port type names (D-GE-013: a port type is a
// name, not a CLR type). Two families: concrete port types, registered in
// the TypeRegistry and carrying data; and the placeholder type name
// (D-GE-033), which carries activation only and is never registered.
public static class TypeNames
{
    // Concrete port types.
    public const string ModelRef = "Spondere.ModelRef";

    public const string SystemPrompt = "Spondere.SystemPrompt";

    public const string UserMessage = "Spondere.UserMessage";

    public const string LlmInferenceResponse = "Spondere.LlmInferenceResponse";

    public const string LlmContext = "Spondere.LlmContext";

    public const string LlmInferenceRequest = "Spondere.LlmInferenceRequest";

    public const string InferenceParameters = "Spondere.InferenceParameters";

    public const string BoolFlag = "Spondere.BoolFlag";

    // Placeholder types
    public const string ActivationSignal = "Spondere.ActivationSignal";
}
