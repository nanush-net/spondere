using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Inference;

// Inference parameters. Extensible: future fields (top_p, frequency_penalty,
// presence_penalty, seed, stop, etc.) land here without changing the request
// type. Config-surfaced as one free-form field (D-GE-061).
public sealed record InferenceParameters : IGraphType
{
    public float? Temperature { get; init; }

    public int? MaxTokens { get; init; }

    public static TypeDefinition TypeDefinition =>
        new()
        {
            TypeName = TypeNames.InferenceParameters,
            ClrType = typeof(InferenceParameters),
            Surfacing = Surfacing.Auto,
            SupportsPool = false,
            SupportsFreeForm = true,
            Widget = Widget.NumberFields
        };
}
