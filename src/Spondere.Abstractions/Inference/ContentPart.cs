namespace Spondere.Abstractions.Inference;

// One part of a message's content. The extractor resolves the payload before the
// part reaches the adapter - the adapter is pure serialization (D-GE-062).
// Type "text" -> Text populated (resolved text).
// Type "image" | "audio" | "video" -> Bytes + MediaType populated (the adapter
// encodes binary as a base64 data URI). Video is typed even if no current
// adapter supports it.
// ContentRef is optional provenance identity; the adapter ignores it.
public sealed record ContentPart
{
    public required string Type { get; init; }

    public string? Text { get; init; }

    public ReadOnlyMemory<byte>? Bytes { get; init; }

    public string? MediaType { get; init; }

    public string? ContentRef { get; init; }

    public static ContentPart FromText(string text) =>
        new() { Type = "text", Text = text };
}
