namespace Spondere.Abstractions.Inference;

// One message in the canonical request. Role: "system", "user", "assistant", "tool".
// Content is multimodal: text, images, audio.
public sealed record InferenceMessage
{
    public required string Role { get; init; }

    public required IReadOnlyList<ContentPart> Content { get; init; }
}