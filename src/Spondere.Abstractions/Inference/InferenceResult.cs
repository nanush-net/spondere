namespace Spondere.Abstractions.Inference;

/// <summary>The structured result of one inference call.</summary>
/// <remarks>
/// Live displayable content reaches the run through an <see cref="Capabilities.Interfaces.IContentStream"/>
/// while it streams; this record carries the settled result. Output that is not displayable, such as an
/// embedding, travels here to the node's outputs.
/// </remarks>
public sealed record InferenceResult
{
    /// <summary>The response content parts.</summary>
    /// <value>Empty when the provider returned no content.</value>
    public required IReadOnlyList<ContentPart> Content { get; init; }

    /// <summary>The reasoning content parts.</summary>
    /// <value>Null when the provider returned no reasoning content. Populated by reasoning models.</value>
    public IReadOnlyList<ContentPart>? Reasoning { get; init; }

    /// <summary>The tool calls the provider requested.</summary>
    /// <value>Null when the provider requested no tool call.</value>
    public IReadOnlyList<ToolCall>? ToolCalls { get; init; }

    /// <summary>The embedding the provider returned.</summary>
    /// <value>Null for a non-embedding call.</value>
    public float[]? Embedding { get; init; }

    /// <summary>The reason the provider stopped generating.</summary>
    /// <value>Null when the provider supplies no reason.</value>
    public string? FinishReason { get; init; }
}
