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

    /// <summary>The nucleus sampling probability.</summary>
    /// <value>Null leaves the choice to the provider.</value>
    public float? TopP { get; init; }

    /// <summary>The number of highest-probability tokens to keep.</summary>
    /// <value>Null leaves the choice to the provider.</value>
    public int? TopK { get; init; }

    /// <summary>The penalty for repeating tokens that have appeared.</summary>
    /// <value>Null leaves the choice to the provider.</value>
    public float? PresencePenalty { get; init; }

    /// <summary>The penalty for repeating tokens proportional to their frequency.</summary>
    /// <value>Null leaves the choice to the provider.</value>
    public float? FrequencyPenalty { get; init; }

    /// <summary>The reasoning effort to request.</summary>
    /// <value>Null leaves the choice to the provider. <see cref="ThinkingLevel.None"/> disables reasoning.</value>
    public ThinkingLevel? Thinking { get; init; }

    /// <summary>The type metadata for the parameter set.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(InferenceParameters),
            SupportsPool = false,
            SupportsEmbedded = true,
            Fields =
            [
                new() { Name = nameof(Temperature), Widget = Widget.FloatField, Optional = true },
                new() { Name = nameof(MaxTokens), Widget = Widget.IntField, Optional = true },
                new() { Name = nameof(TopP), Widget = Widget.FloatField, Optional = true },
                new() { Name = nameof(TopK), Widget = Widget.IntField, Optional = true },
                new() { Name = nameof(PresencePenalty), Widget = Widget.FloatField, Optional = true },
                new() { Name = nameof(FrequencyPenalty), Widget = Widget.FloatField, Optional = true },
                new()
                {
                    Name = nameof(Thinking),
                    Widget = Widget.Select,
                    Optional = true,
                    SelectOptions = ["none", "low", "medium", "high", "max"],
                },
            ]
        };
}
