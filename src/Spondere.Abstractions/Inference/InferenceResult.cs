namespace Spondere.Abstractions.Inference;

// Canonical result shape. Live displayable content (response tokens)
// went through IContentStream during streaming; this is the structured result.
// Non-displayable outputs (embeddings) go through here -> NodeResult.Outputs.
// Reasoning carries thinking/reasoning traces (o1, DeepSeek R1, etc.).
public sealed record InferenceResult
{
    public required IReadOnlyList<ContentPart> Content { get; init; }

    public IReadOnlyList<ContentPart>? Reasoning { get; init; }

    public IReadOnlyList<ToolCall>? ToolCalls { get; init; }

    public float[]? Embedding { get; init; }

    public string? FinishReason { get; init; }
}