namespace Spondere.Abstractions.Types.Resources;

// LLM response payload carried on a port. Port-only: a runtime payload, not
// config - neither pool nor free-form, so it is never config-surfaced
// (D-GE-057). Registered so the extractor does not misreport it as missing
// (D-CS-043).
public sealed record LlmInferenceResponse : IGraphType
{
    public required string Text { get; init; }

    public static TypeDefinition TypeDefinition =>
        new()
        {
            TypeName = TypeNames.LlmInferenceResponse,
            ClrType = typeof(LlmInferenceResponse),
            Surfacing = Surfacing.Authored,
            SupportsPool = false,
            SupportsFreeForm = false
        };
}
