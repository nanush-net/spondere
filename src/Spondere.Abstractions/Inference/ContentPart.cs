namespace Spondere.Abstractions.Inference;

/// <summary>One part of a message's content. used to receive and send inference requests</summary>
/// <remarks>
/// A part is either text or binary, decided by <see cref="Type"/>. For "text", <see cref="Text"/> carries
/// the resolved text. For "image", "audio", or "video", <see cref="Bytes"/> and <see cref="MediaType"/>
/// carry the binary payload and the adapter encodes it as a base64 data URI.
/// The content is resolved before the part reaches an adapter, so the adapter fetches nothing.
/// </remarks>
public sealed record ContentPart : IInferencePart
{
    /// <inheritdoc/>
    public  InferencePartKind Kind { get; init; }

    /// <summary>The part's content type.</summary>
    /// <value>"text", "image", "audio", or "video".</value>
    public required ContentPartType Type { get; init; }

    /// <summary>The part's text.</summary>
    /// <value>Set when <see cref="Type"/> is "text"; null otherwise.</value>
    public string? Text { get; init; }

    /// <summary>The part's binary payload.</summary>
    /// <value>Set when <see cref="Type"/> is binary; null for text.</value>
    public ReadOnlyMemory<byte>? Bytes { get; init; }

    /// <summary>The media type of the binary payload.</summary>
    /// <value>Set when <see cref="Type"/> is binary; null for text.</value>
    public string? MediaType { get; init; }

    /// <summary>The content reference the part was resolved from.</summary>
    /// <value>Optional provenance. An adapter ignores this field.</value>
    public string? ContentRef { get; init; }

    /// <summary>Creates a text part.</summary>
    /// <param name="text">Text content.</param>
    /// <returns>A part with <see cref="Type"/> set to "text". Never null.</returns>
    public static ContentPart FromText(string text) =>
        new() { Type = ContentPartType.Text, Text = text };
}

public enum ContentPartType
{
    Text,
    Image,
    Video,
    Audio,
}
