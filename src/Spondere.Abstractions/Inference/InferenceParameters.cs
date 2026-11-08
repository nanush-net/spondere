using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Inference;

/// <summary>The sampling parameters for an inference request.</summary>
/// <remarks>
/// Config-surfaced as one embedded field, so a profile supplies the whole parameter set. A null field
/// leaves the choice to the provider.
/// </remarks>
public sealed record InferenceParameters : IGraphType
{
    /// <summary>The sampling temperature.</summary>
    /// <value>Null leaves the choice to the provider.</value>
    public float? Temperature { get; init; }

    /// <summary>The maximum number of tokens to generate.</summary>
    /// <value>Null leaves the choice to the provider.</value>
    public int? MaxTokens { get; init; }

    /// <summary>The type metadata for the parameter set.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(InferenceParameters),
            SupportsPool = false,
            SupportsEmbedded = true,
            Fields =
            [
                new() { Name = nameof(Temperature), Widget = Widget.FloatField },
                new() { Name = nameof(MaxTokens), Widget = Widget.IntField }
            ]
        };
}
