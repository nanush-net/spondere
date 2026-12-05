namespace Spondere.Abstractions.Content;

/// <summary>What a file is, classified for intake.</summary>
public sealed record ContentFormat
{
    /// <summary>The media category the content is carried as.</summary>
    public required MediaType MediaType { get; init; }

    /// <summary>The file format without media prefix, or the MIME subtype for text formats.</summary>
    public required string FileFormat { get; init; }
}

/// <summary>Maps file extensions and MIME types to the media type the system carries them as.</summary>
/// <remarks>
/// The one owner of format classification. Intake paths call this instead of keeping their own tables.
/// The extension table is the base; the MIME index is derived from it, so a format is added in one place.
/// A format that is not listed returns null; the caller decides what a refusal means.
/// SVG is classified as text: it is XML the model can read, not media a provider can consume as an image.
/// </remarks>
public static class ContentClassifier
{
    private static readonly Dictionary<string, ContentFormat> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        ["png"] = Image("png"),
        ["jpg"] = Image("jpg"),
        ["jpeg"] = Image("jpeg"),
        ["gif"] = Image("gif"),
        ["webp"] = Image("webp"),
        ["txt"] = Text("txt"),
        ["md"] = Text("md"),
        ["csv"] = Text("csv"),
        ["html"] = Text("html"),
        ["xml"] = Text("xml"),
        ["json"] = Text("json"),
        ["svg"] = Text("svg"),
        ["mp3"] = Audio("mp3"),
        ["wav"] = Audio("wav"),
        ["ogg"] = Audio("ogg"),
        ["flac"] = Audio("flac"),
        ["m4a"] = Audio("m4a"),
        ["mp4"] = Video("mp4"),
        ["mov"] = Video("mov"),
        ["webm"] = Video("webm"),
        ["mkv"] = Video("mkv"),
        ["avi"] = Video("avi"),
    };

    private static readonly Dictionary<string, string[]> AdditionalMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["txt"] = ["text/plain"],
        ["md"] = ["text/markdown"],
        ["xml"] = ["application/xml", "text/xml"],
        ["json"] = ["application/json"],
        ["svg"] = ["image/svg+xml"],
        ["mp3"] = ["audio/mpeg"],
        ["wav"] = ["audio/x-wav"],
        ["m4a"] = ["audio/mp4"],
        ["mov"] = ["video/quicktime"],
        ["mkv"] = ["video/x-matroska"],
    };

    private static readonly Dictionary<string, ContentFormat> ByMimeType = BuildMimeIndex();

    /// <summary>The extensions intake accepts, sorted ordinal, for refusal messages.</summary>
    public static IReadOnlyList<string> SupportedExtensions { get; } =
        ByExtension.Keys.OrderBy(key => key, StringComparer.Ordinal).ToList();

    /// <summary>Classifies a file extension.</summary>
    /// <param name="extension">The extension, with or without the leading dot. Case-insensitive.</param>
    /// <returns>The format, or null when the extension is not supported.</returns>
    public static ContentFormat? FromExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
            return null;

        return ByExtension.TryGetValue(extension.Trim().TrimStart('.'), out ContentFormat? format)
            ? format
            : null;
    }

    /// <summary>Derives the MIME type a binary content is served as.</summary>
    /// <remarks>
    /// A text format's MIME type is not derived this way: the extension-derived type of a text format is not its
    /// registered type ("txt" would derive "text/txt"), so text keeps an explicit type.
    /// </remarks>
    /// <param name="mediaType">The binary media category. Must not be <see cref="MediaType.Text"/>.</param>
    /// <param name="fileFormat">The file format without media prefix, e.g. "png".</param>
    /// <returns>The MIME type, e.g. "image/png". Never null.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mediaType"/> is <see cref="MediaType.Text"/>.</exception>
    public static string BinaryMimeType(MediaType mediaType, string fileFormat) => mediaType switch
    {
        MediaType.Image => $"image/{fileFormat}",
        MediaType.Audio => $"audio/{fileFormat}",
        MediaType.Video => $"video/{fileFormat}",
        _ => throw new ArgumentOutOfRangeException(
            nameof(mediaType), mediaType, "A text format has no binary MIME type.")
    };

    /// <summary>Classifies a MIME type, ignoring any parameters.</summary>
    /// <param name="mimeType">The MIME type, e.g. "text/plain; charset=utf-8".</param>
    /// <returns>The format, or null when the type is not supported.</returns>
    public static ContentFormat? FromMimeType(string? mimeType)
    {
        if (string.IsNullOrWhiteSpace(mimeType))
            return null;

        string key = mimeType.Split(';', 2)[0].Trim();
        return ByMimeType.TryGetValue(key, out ContentFormat? format)
            ? format
            : null;
    }

    /// <summary>Builds the MIME index from the extension table.</summary>
    /// <remarks>Each format is indexed under its derived MIME type and under every additional type listed for its extension.</remarks>
    private static Dictionary<string, ContentFormat> BuildMimeIndex()
    {
        Dictionary<string, ContentFormat> byMimeType = new(StringComparer.OrdinalIgnoreCase);

        foreach ((string extension, ContentFormat format) in ByExtension)
        {
            byMimeType[MimeTypeOf(extension, format.MediaType)] = format;

            if (AdditionalMimeTypes.TryGetValue(extension, out string[]? additional))
                foreach (string mimeType in additional)
                    byMimeType[mimeType] = format;
        }

        return byMimeType;
    }

    private static string MimeTypeOf(string extension, MediaType mediaType) => mediaType switch
    {
        MediaType.Image => $"image/{extension}",
        MediaType.Audio => $"audio/{extension}",
        MediaType.Video => $"video/{extension}",
        _ => $"text/{extension}"
    };

    private static ContentFormat Image(string format) => new() { MediaType = MediaType.Image, FileFormat = format };

    private static ContentFormat Audio(string format) => new() { MediaType = MediaType.Audio, FileFormat = format };

    private static ContentFormat Video(string format) => new() { MediaType = MediaType.Video, FileFormat = format };

    private static ContentFormat Text(string format) => new() { MediaType = MediaType.Text, FileFormat = format };
}
