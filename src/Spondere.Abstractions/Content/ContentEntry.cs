using System.Text;

namespace Spondere.Abstractions.Content;

/// <summary>The universal content unit used by the event system, projections, and the emitter.</summary>
/// <remarks>
/// A content entry is either text or binary, decided by <see cref="ContentInfo"/>'s
/// <see cref="ContentInfo.MediaType"/>. For text, <see cref="Text"/> carries the string. For binary,
/// <see cref="Bytes"/> carries the payload and <see cref="ContentInfo"/>'s <see cref="ContentInfo.FileFormat"/>
/// names the file format. The two payload fields are mutually exclusive.
/// The <see cref="ContentInfo"/>'s <see cref="ContentInfo.ContentRef"/> is the SHA-256 hash of the content bytes
/// (UTF-8 for text, raw for binary), computed by the factory methods before emission.
/// </remarks>
public sealed record ContentEntry
{
    /// <summary>The content's identity and type metadata.</summary>
    public required ContentInfo ContentInfo { get; init; }

    /// <summary>The text string, set when the media type is text.</summary>
    public string? Text { get; init; }

    /// <summary>The binary payload, set when the media type is not text.</summary>
    public ReadOnlyMemory<byte>? Bytes { get; init; }

    /// <summary>Creates a text content entry.</summary>
    /// <param name="text">Text content.</param>
    /// <param name="fileName">The name of the file the text came from, or null. Must be a name, not a path.</param>
    /// <returns>A content entry with media type set to text, <see cref="Text"/> set, and <see cref="ContentInfo.ContentRef"/> computed from the UTF-8 bytes.</returns>
    public static ContentEntry FromText(string text, string? fileName = null)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        string contentRef = ContentHasher.ComputeHash(bytes);

        return new ContentEntry
        {
            ContentInfo = new ContentInfo { ContentRef = contentRef, MediaType = MediaType.Text, FileName = fileName },
            Text = text
        };
    }

    /// <summary>Creates a binary content entry.</summary>
    /// <param name="mediaType">The binary media category. Must not be <see cref="MediaType.Text"/>.</param>
    /// <param name="fileFormat">The file format without media prefix, e.g. "png".</param>
    /// <param name="bytes">The binary payload.</param>
    /// <param name="fileName">The name of the file the bytes came from, or null. Must be a name, not a path.</param>
    /// <returns>A content entry with <see cref="Bytes"/> set, <see cref="ContentInfo.FileFormat"/> set, and <see cref="ContentInfo.ContentRef"/> computed from the bytes.</returns>
    public static ContentEntry FromBinary(MediaType mediaType, string fileFormat, ReadOnlyMemory<byte> bytes, string? fileName = null)
    {
        string contentRef = ContentHasher.ComputeHash(bytes.Span);

        return new ContentEntry
        {
            ContentInfo = new ContentInfo { ContentRef = contentRef, MediaType = mediaType, FileFormat = fileFormat, FileName = fileName },
            Bytes = bytes
        };
    }

    /// <summary>Creates an entry from a content payload.</summary>
    /// <param name="payload">The payload to carry. A text payload becomes a text entry; any other payload becomes a binary entry.</param>
    /// <returns>An entry carrying the payload's content, with the reference computed from its bytes.</returns>
    /// <exception cref="InvalidOperationException">A text payload carries no text, or a binary payload carries no bytes.</exception>
    public static ContentEntry FromPayload(ContentPayload payload)
    {
        if (payload.MediaType == MediaType.Text)
            return FromText(payload.Text
                ?? throw new InvalidOperationException("A text content payload carries no text."), payload.FileName);

        if (payload.Bytes is null)
            throw new InvalidOperationException("A binary content payload carries no bytes.");

        return FromBinary(payload.MediaType, payload.FileFormat ?? "bin", payload.Bytes.Value, payload.FileName);
    }
}
