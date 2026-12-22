using Spondere.Abstractions.Tools;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Abstractions.Inference;

/// <summary>Everything an adapter needs to produce one provider request.</summary>
/// <remarks>
/// A request builder node constructs this from a context window and the config-surfaced inputs. Produced
/// by the request builder and consumed by the node that dispatches inference.
/// </remarks>
public sealed record LlmInferenceRequest : IGraphType
{
    /// <summary>The model to invoke.</summary>
    /// <value>Never null. Carries the model id and the provider binding.</value>
    public required ModelRef Model { get; init; }

    /// <summary>The endpoint the request travels through.</summary>
    /// <value>Never null. Filled by the request builder from the endpoint input port.</value>
    public required EndpointRef Endpoint { get; init; }

    /// <summary>The system prompt.</summary>
    /// <value>Null when the request carries no system prompt. Inline for alpha; becomes a content reference resolved before the adapter.</value>
    public string? SystemPrompt { get; init; }

    /// <summary>The tools the model may call.</summary>
    /// <value>Null when the request offers no tool.</value>
    public IReadOnlyList<ToolDescriptor>? Tools { get; init; }

    /// <summary>Whether the model may call tools.</summary>
    /// <value>Null leaves the choice to the provider (sent as "auto" when tools are present). "auto" lets the model decide; "none" forbids tool calls while still presenting the tools.</value>
    public ToolChoice? ToolChoice { get; init; }

    /// <summary>The sampling parameters.</summary>
    /// <value>Null when the request carries none.</value>
    public InferenceParameters? Parameters { get; init; }

    /// <summary>The conversation history.</summary>
    /// <value>Never null.</value>
    public required LlmContext LlmContext { get; init; }

    /// <summary>The type metadata for the request.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(LlmInferenceRequest),
            SupportsPool = false,
            SupportsEmbedded = false
        };
}
