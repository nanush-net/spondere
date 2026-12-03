using Spondere.Abstractions.Inference;

namespace Spondere.Abstractions.Types.Resources;

/// <summary>The structured result of one inference call.</summary>
/// <remarks>
/// Live displayable content reaches the run through an <see cref="Capabilities.Interfaces.IContentStream"/>
/// while it streams; this record carries the settled result. Output that is not displayable, such as an
/// embedding, travels here to the node's outputs.
/// </remarks>
public sealed record InferenceResult : IGraphType
{

    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(InferenceResult),
            DisplayName = "Inference Result",
            SupportsEmbedded = false,
            SupportsPool = false
        };

    /// <summary>The result's parts, in the order the provider streamed them.</summary>
    /// <value>Empty when the provider returned nothing.</value>
    public required IReadOnlyList<IInferencePart> Parts { get; init; }

    /// <summary>The reason the provider stopped generating.</summary>
    /// <value>Null when the provider supplies no reason.</value>
    public string? FinishReason { get; init; }

    /// <summary>The token accounting for the call, when the provider supplies usage data.</summary>
    /// <value>Null when the provider returns no usage information.</value>
    public InferenceUsage? Usage { get; init; }
}
