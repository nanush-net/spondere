using Spondere.Abstractions.Content;

namespace Spondere.Client.FileSystem;

/// <summary>A file rendered for display in the browser.</summary>
/// <remarks>
/// A binary file's preview is a base64 data URL the browser renders inline. A text file has no data URL: it carries
/// its name and format only, and the browser labels it without a thumbnail.
/// A preview is built from the payload the intake path read, so an image preview shows the bytes that would be sent
/// to the model.
/// </remarks>
public sealed record FilePreview
{
    /// <summary>The file's name, without its directory, or null when the file had no name.</summary>
    public string? FileName { get; }

    /// <summary>The file format without media prefix, e.g. "png", or null for a text read.</summary>
    public string? FileFormat { get; }

    /// <summary>The content as a base64 data URL, or null for a text file.</summary>
    public string? DataUrl { get; }

    private FilePreview(string? fileName, string? fileFormat, string? dataUrl)
    {
        FileName = fileName;
        FileFormat = fileFormat;
        DataUrl = dataUrl;
    }

    /// <summary>Creates the preview of a payload read from a file.</summary>
    /// <param name="payload">The payload to preview.</param>
    /// <returns>A binary file's preview carrying its content as a data URL, or a text file's preview carrying no data URL. Never null.</returns>
    /// <exception cref="InvalidOperationException">A binary payload carries no bytes, or no file format.</exception>
    public static FilePreview FromPayload(ContentPayload payload)
    {
        if (payload.MediaType == MediaType.Text)
            return new FilePreview(payload.FileName, payload.FileFormat, null);

        if (payload.Bytes is not { } bytes)
            throw new InvalidOperationException("A binary content payload carries no bytes.");

        string fileFormat = payload.FileFormat
            ?? throw new InvalidOperationException("A binary content payload carries no file format.");

        string mimeType = ContentClassifier.BinaryMimeType(payload.MediaType, fileFormat);
        return new FilePreview(
            payload.FileName,
            fileFormat,
            $"data:{mimeType};base64,{Convert.ToBase64String(bytes.Span)}");
    }
}
