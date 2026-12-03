using Spondere.Abstractions.Content;

namespace Spondere.Abstractions.Inference;

/// <summary>One part of a message's content in the inference layer.</summary>
/// <remarks>
/// Wraps a <see cref="ContentEntry"/> and adds the inference-specific <see cref="Kind"/>. The entry carries
/// the content's identity, type metadata, and resolved payload (text or bytes). Text is accessed through
/// <see cref="ContentEntry.Text"/> via <see cref="Entry"/> — no separate convenience field.
/// Replaces <c>ContentPart</c>. <see cref="ToolCall"/> is a separate <see cref="IInferencePart"/> that does
/// not wrap a <see cref="ContentEntry"/>.
/// </remarks>
public sealed record InferenceContentPart : IInferencePart
{
    /// <summary>The content this part carries.</summary>
    public required ContentEntry Entry { get; init; }

    /// <inheritdoc/>
    public InferencePartKind Kind { get; init; }
}
