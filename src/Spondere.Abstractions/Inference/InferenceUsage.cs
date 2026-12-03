namespace Spondere.Abstractions.Inference;

/// <summary>The normalized token accounting for one inference call.</summary>
/// <remarks>
/// One adapter maps each provider's usage shape into these fields. InputTokens,
/// OutputTokens, and TotalTokens are always present: every provider returns
/// input and output, and the adapter computes total as their sum when the
/// provider omits it. The remaining fields are present only when the provider
/// reports them.
/// </remarks>
public sealed record InferenceUsage
{
    /// <summary>The number of tokens in the request.</summary>
    public required int InputTokens { get; init; }

    /// <summary>The number of tokens in the response.</summary>
    public required int OutputTokens { get; init; }

    /// <summary>The total token count for the call.</summary>
    /// <value>The provider's total when it supplies one; the sum of input and output tokens otherwise.</value>
    public required int TotalTokens { get; init; }

    /// <summary>The number of input tokens served from a prompt cache, when the provider reports it.</summary>
    public int? CachedInputTokens { get; init; }

    /// <summary>The number of input tokens written to a prompt cache, when the provider reports it.</summary>
    public int? CacheWriteTokens { get; init; }

    /// <summary>The number of output tokens spent on reasoning, when the provider breaks them out.</summary>
    /// <remarks>
    /// OpenAI and Gemini report this separately. Anthropic bills reasoning as
    /// output. Bedrock is model-dependent.
    /// </remarks>
    public int? ReasoningTokens { get; init; }

    /// <summary>The number of tokens consumed by audio input or output, when the provider reports it.</summary>
    public int? AudioTokens { get; init; }

    /// <summary>The number of prompt tokens consumed by tool use, when the provider reports it.</summary>
    /// <remarks>Only Gemini reports this separately.</remarks>
    public int? ToolUsePromptTokens { get; init; }
}
