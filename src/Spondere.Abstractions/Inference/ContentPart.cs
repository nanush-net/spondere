namespace Spondere.Abstractions.Inference;

// One part of a message's content. Multimodal shape:
// Type "text" -> Text populated.
// Type "image_url" -> Url populated (HTTP URLs and base64 data URIs; OpenAI puts both in image_url.url).
// Type "audio" -> Url populated.
// Only Text is implemented in the vertical slice; the rest are typed placeholders.
public sealed record ContentPart
{
    public required string Type { get; init; }

    public string? Text { get; init; }

    public string? Url { get; init; }

    public static ContentPart FromText(string text) =>
        new() { Type = "text", Text = text };

    public static ContentPart FromImageUrl(string url) =>
        new() { Type = "image_url", Url = url };

    public static ContentPart FromAudio(string url) =>
        new() { Type = "audio", Url = url };
}