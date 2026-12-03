namespace Spondere.Abstractions.Content;

/// <summary>The high-level category of a content payload.</summary>
/// <remarks>
/// The category tells a consumer whether the payload is text or binary, and which binary family it belongs to.
/// <see cref="MediaType.Text"/> means the payload is a UTF-8 string; every other value means binary.
/// </remarks>
public enum MediaType
{
    Text,
    Image,
    Audio,
    Video,
}
