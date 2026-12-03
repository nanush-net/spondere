namespace Spondere.Abstractions.Content;

/// <summary>The identity and type metadata of one piece of content.</summary>
/// <remarks>
/// Carries the content's reference (its SHA-256 hash) and its media type metadata, but not the payload.
/// This is the shape that rides the event envelope: bytes stay off the tape. Serialized as
/// <c>{ "ref": "...", "media_type": "image", "file_format": "png", "file_name": "photo.png" }</c>.
/// Embedded in <see cref="ContentEntry"/> as the identity and metadata of the full content unit,
/// and used directly on the envelope's <c>content</c> array as the per-entry reference.
/// </remarks>
public sealed record ContentInfo
{
    /// <summary>The content reference — SHA-256 hash, lower-case hex.</summary>
    public required string ContentRef { get; init; }

    /// <summary>The high-level media category.</summary>
    public required MediaType MediaType { get; init; }

    /// <summary>The file format without media prefix, or null for text.</summary>
    /// <value>For example "png", "jpg", "wav", "mp3". Null when <see cref="MediaType"/> is <see cref="MediaType.Text"/>.</value>
    public string? FileFormat { get; init; }

    /// <summary>The name of the file the content came from, or null when it did not come from a named file.</summary>
    /// <value>A bare file name, never a path. Never set from a path; intake passes <c>Path.GetFileName</c>.</value>
    public string? FileName { get; init; }
}
