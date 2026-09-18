namespace Spondere.Abstractions.Inference;

// Inference parameters. Extensible: future fields (top_p, frequency_penalty,
// presence_penalty, seed, stop, etc.) land here without changing InferenceRequest.
public sealed record InferenceParameters
{
    public float? Temperature { get; init; }

    public int? MaxTokens { get; init; }
}