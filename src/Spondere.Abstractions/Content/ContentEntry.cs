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
    /// <returns>A content entry with media type set to text, <see cref="Text"/> set, and <see cref="ContentInfo.ContentRef"/> computed from the UTF-8 bytes.</returns>
    public static ContentEntry FromText(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        string contentRef = ContentHasher.ComputeHash(bytes);

        return new ContentEntry
        {
            ContentInfo = new ContentInfo { ContentRef = contentRef, MediaType = MediaType.Text },
            Text = text
        };
    }

    /// <summary>Creates a binary content entry.</summary>
    /// <param name="mediaType">The binary media category. Must not be <see cref="MediaType.Text"/>.</param>
    /// <param name="fileFormat">The file format without media prefix, e.g. "png".</param>
    /// <param name="bytes">The binary payload.</param>
    /// <returns>A content entry with <see cref="Bytes"/> set, <see cref="ContentInfo.FileFormat"/> set, and <see cref="ContentInfo.ContentRef"/> computed from the bytes.</returns>
    public static ContentEntry FromBinary(MediaType mediaType, string fileFormat, ReadOnlyMemory<byte> bytes)
    {
        string contentRef = ContentHasher.ComputeHash(bytes.Span);

        return new ContentEntry
        {
            ContentInfo = new ContentInfo { ContentRef = contentRef, MediaType = mediaType, FileFormat = fileFormat },
            Bytes = bytes
        };
    }
}
