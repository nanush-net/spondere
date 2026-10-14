using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Abstractions.Inference;

// Everything the adapter needs to produce a provider request (D-GE-061). The
// request builder constructs this from LlmContext + config-surfaced inputs.
// Replaces InferenceRequest.
public sealed record LlmInferenceRequest : IGraphType
{
    public required ModelRef Model { get; init; }

    // placeholder: inline for alpha. Becomes a content_ref resolved before the
    // adapter (a request-builder concern), when the stream-state workstream lands.
    public string? SystemPrompt { get; init; }

    public IReadOnlyList<ToolDefinition>? Tools { get; init; }

    public InferenceParameters? Parameters { get; init; }

    public required LlmContext LlmContext { get; init; }

    public static TypeDefinition TypeDefinition =>
        new()
        {
            TypeName = TypeNames.LlmInferenceRequest,
            ClrType = typeof(LlmInferenceRequest),
            Surfacing = Surfacing.Authored,
            SupportsPool = false,
            SupportsFreeForm = false
        };
}
