namespace Spondere.Abstractions.Content;

/// <summary>One part of raw content a producer passes on before it becomes a content-addressed entry.</summary>
/// <remarks>
/// Mirrors the payload shape of <see cref="ContentEntry"/> without the content reference. A consumer turns
/// <see cref="ContentPayload"/> records into <see cref="ContentEntry"/> records before storing and emitting.
/// A text part sets <see cref="Text"/>; a binary part sets <see cref="Bytes"/> and <see cref="FileFormat"/>.
/// The two payload fields are mutually exclusive.
/// A payload carries no content reference. The entry made from it computes the reference.
/// </remarks>
public sealed record ContentPayload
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

    /// <summary>The name of the file the part came from, or null when it did not come from a named file.</summary>
    /// <value>A bare file name, never a path.</value>
    public string? FileName { get; init; }

    /// <summary>Creates a text part.</summary>
    /// <param name="text">Text content.</param>
    /// <param name="fileName">The name of the file the text came from, or null. Must be a name, not a path.</param>
    /// <returns>A part with media type set to text and <see cref="Text"/> set.</returns>
    public static ContentPayload FromText(string text, string? fileName = null) =>
        new() { MediaType = MediaType.Text, Text = text, FileName = fileName };

    /// <summary>Creates a binary part.</summary>
    /// <param name="mediaType">The binary media category. Must not be <see cref="MediaType.Text"/>.</param>
    /// <param name="fileFormat">The file format without media prefix, e.g. "png".</param>
    /// <param name="bytes">The binary payload.</param>
    /// <param name="fileName">The name of the file the bytes came from, or null. Must be a name, not a path.</param>
    /// <returns>A part with <see cref="Bytes"/> set, <see cref="FileFormat"/> set, and <see cref="MediaType"/> set.</returns>
    public static ContentPayload FromBinary(MediaType mediaType, string fileFormat, ReadOnlyMemory<byte> bytes, string? fileName = null) =>
        new() { MediaType = mediaType, FileFormat = fileFormat, Bytes = bytes, FileName = fileName };
}
