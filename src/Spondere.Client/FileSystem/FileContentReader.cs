using Spondere.Abstractions.Content;
using Spondere.Client.Configuration;

namespace Spondere.Client.FileSystem;

/// <summary>Reads a file the user picked into a content payload.</summary>
/// <remarks>
/// This is read access on the user's own authority, at intake time, so no policy is consulted. The format
/// classification is owned by <see cref="ContentClassifier"/>; a file whose extension is not supported is refused.
/// Files above <see cref="ClientSettings.MaxAttachmentFileSizeBytes"/> are refused before the read.
/// Text formats (including svg) are read as text; everything else is read as bytes.
/// </remarks>
public sealed class FileContentReader
{
    private readonly ClientSettings _settings;

    /// <summary>Creates a reader with the client's attachment limits.</summary>
    /// <param name="settings">The client's configuration.</param>
    public FileContentReader(ClientSettings settings) => _settings = settings;

    /// <summary>Reads a file into a content payload.</summary>
    /// <param name="path">Path of the file to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The payload on success; a result carrying the reason otherwise. Never null.</returns>
    public async Task<FileContentReadResult> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            return FileContentReadResult.Fail("No file path was given.");

        ContentFormat? format = ContentClassifier.FromExtension(Path.GetExtension(path));
        if (format is null)
            return FileContentReadResult.Fail(
                $"'{path}' is not a supported attachment type. Supported: {string.Join(", ", ContentClassifier.SupportedExtensions)}.");

        if (!File.Exists(path))
            return FileContentReadResult.Fail($"The file '{path}' does not exist.");

        long size = new FileInfo(path).Length;
        if (size > _settings.MaxAttachmentFileSizeBytes)
            return FileContentReadResult.Fail(
                $"The file '{path}' is {size} bytes; attachments are limited to {_settings.MaxAttachmentFileSizeBytes} bytes.");

        string fileName = Path.GetFileName(path);
        try
        {
            if (format.MediaType == MediaType.Text)
                return FileContentReadResult.Ok(ContentPayload.FromText(
                    await File.ReadAllTextAsync(path, cancellationToken), fileName));

            byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken);
            return FileContentReadResult.Ok(
                ContentPayload.FromBinary(format.MediaType, format.FileFormat, bytes, fileName));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FileContentReadResult.Fail($"The file '{path}' could not be read: {exception.Message}");
        }
    }
}

/// <summary>The outcome of reading one file into a content payload.</summary>
public sealed record FileContentReadResult
{
    /// <summary>The read payload, or null when the read failed.</summary>
    public ContentPayload? Payload { get; }

    /// <summary>Why the read failed, or null on success.</summary>
    public string? Error { get; }

    private FileContentReadResult(ContentPayload? payload, string? error)
    {
        Payload = payload;
        Error = error;
    }

    /// <summary>A read that produced a payload.</summary>
    /// <param name="payload">The content read from the file.</param>
    /// <returns>A successful result. Never null.</returns>
    public static FileContentReadResult Ok(ContentPayload payload) => new(payload, null);

    /// <summary>A read that failed.</summary>
    /// <param name="error">Why the read failed.</param>
    /// <returns>A failed result. Never null.</returns>
    public static FileContentReadResult Fail(string error) => new(null, error);
}
