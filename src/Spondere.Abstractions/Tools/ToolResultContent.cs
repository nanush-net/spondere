using Spondere.Abstractions.Content;

namespace Spondere.Abstractions.Tools;

/// <summary>One part of a tool's output.</summary>
/// <remarks>
/// Mirrors the payload shape of <see cref="ContentEntry"/> without the content reference — the node
/// constructs full <see cref="ContentEntry"/> records from <see cref="ToolResultContent"/> records before
/// storing and emitting. A text part sets <see cref="Text"/>; a binary part sets <see cref="Bytes"/> and
/// <see cref="FileFormat"/>. The two payload fields are mutually exclusive.
/// </remarks>
public sealed record ToolResultContent
{
    /// <summary>The high-level media category.</summary>
    public required MediaType MediaType { get; init; }

    /// <summary>The file format without media prefix, or null for text.</summary>
    /// <value>For example "png", "jpg", "wav", "mp3". Null when <see cref="MediaType"/> is <see cref="MediaType.Text"/>.</value>
    public string? FileFormat { get; init; }

    /// <summary>The text string, set when the media type is text.</summary>
    public string? Text { get; init; }

    /// <summary>The binary payload, set when the media type is not text.</summary>
    public ReadOnlyMemory<byte>? Bytes { get; init; }

    /// <summary>Creates a text tool result content part.</summary>
    /// <param name="text">Text content.</param>
    /// <returns>A part with media type set to text and <see cref="Text"/> set.</returns>
    public static ToolResultContent FromText(string text) =>
        new() { MediaType = MediaType.Text, Text = text };

    /// <summary>Creates a binary tool result content part.</summary>
    /// <param name="mediaType">The binary media category. Must not be <see cref="MediaType.Text"/>.</param>
    /// <param name="fileFormat">The file format without media prefix, e.g. "png".</param>
    /// <param name="bytes">The binary payload.</param>
    /// <returns>A part with <see cref="Bytes"/> set, <see cref="FileFormat"/> set, and <see cref="MediaType"/> set.</returns>
    public static ToolResultContent FromBinary(MediaType mediaType, string fileFormat, ReadOnlyMemory<byte> bytes) =>
        new() { MediaType = mediaType, FileFormat = fileFormat, Bytes = bytes };
}
