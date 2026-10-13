using Spondere.Abstractions.Types.Resources;

namespace Spondere.Abstractions.Inference;

// Canonical request shape. Multimodal from the start: messages carry
// ContentPart (text, image, audio). Tools and ToolChoice are null for the
// vertical slice; populated when tools land.
public sealed record InferenceRequest
{
    public required ModelRef Model { get; init; }

    public required IReadOnlyList<InferenceMessage> Messages { get; init; }

    public InferenceParameters? Parameters { get; init; }

    public IReadOnlyList<ToolDefinition>? Tools { get; init; }

    // "auto" when Tools is non-null; omitted otherwise.
    public string? ToolChoice { get; init; }
}