using Spondere.Abstractions.Content;
using Spondere.Client.Configuration;

namespace Spondere.Client.FileSystem;

/// <summary>Writes attachment bytes staged by the browser into the temp directory.</summary>
/// <remarks>
/// Staged files land in the temp root and are left in place. The extension is derived from the declared
/// content type against the supported-format table, never from the caller's file name. The caller's name is
/// used only as a recognisable stem for the staged file name.
/// </remarks>
public sealed class AttachmentStager
{
    private const int MaxStemLength = 40;

    private readonly ClientSettings _settings;
    private readonly ClientDataLayout _layout;

    /// <summary>Creates a stager with the client's attachment limits and layout.</summary>
    /// <param name="settings">The client's configuration.</param>
    /// <param name="layout">The client's on-disk layout.</param>
    internal AttachmentStager(ClientSettings settings, ClientDataLayout layout)
    {
        _settings = settings;
        _layout = layout;
    }

    /// <summary>Writes staged bytes to the temp directory.</summary>
    /// <param name="fileName">The suggested file name. Used as a name only; any path portion is discarded.</param>
    /// <param name="contentType">The declared content type. Must classify against the supported formats.</param>
    /// <param name="bytes">The file bytes.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The staged path on success; a result carrying the reason otherwise. Never null.</returns>
    public async Task<StagedAttachmentResult> StageAsync(
        string fileName,
        string? contentType,
        byte[] bytes,
        CancellationToken cancellationToken = default)
    {
        if (bytes.Length > _settings.MaxAttachmentFileSizeBytes)
            return StagedAttachmentResult.Fail(
                $"The file is {bytes.Length} bytes; attachments are limited to {_settings.MaxAttachmentFileSizeBytes} bytes.");

        ContentFormat? format = ContentClassifier.FromMimeType(contentType);
        if (format is null)
            return StagedAttachmentResult.Fail(
                $"Content type '{contentType ?? "(none)"}' is not a supported attachment type. Supported: {string.Join(", ", ContentClassifier.SupportedExtensions)}.");

        string path = Path.Combine(_layout.TempRoot, StagedFileName(fileName, format.FileFormat));
        if (File.Exists(path))
            path = Path.Combine(_layout.TempRoot, DisambiguatedFileName(fileName, format.FileFormat));

        try
        {
            Directory.CreateDirectory(_layout.TempRoot);
            await File.WriteAllBytesAsync(path, bytes, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return StagedAttachmentResult.Fail($"The staged file could not be written: {exception.Message}");
        }

        return StagedAttachmentResult.Ok(path);
    }

    /// <summary>Builds the staged file name: a sanitized stem, a short timestamp, the classified extension.</summary>
    private static string StagedFileName(string? fileName, string extension)
        => $"{SanitizeStem(Path.GetFileNameWithoutExtension(fileName ?? string.Empty))}{TimeStamp()}.{extension}";

    /// <summary>Builds a staged file name that cannot collide with one already on disk.</summary>
    private static string DisambiguatedFileName(string? fileName, string extension)
        => $"{SanitizeStem(Path.GetFileNameWithoutExtension(fileName ?? string.Empty))}{TimeStamp()}-{Guid.NewGuid():N}.{extension}";

    /// <summary>The short timestamp used in staged file names: month, day, hour, minute.</summary>
    private static string TimeStamp()
    {
        DateTime now = DateTime.Now;
        return $"{now.Month}{now.Day}{now:HH}{now:mm}";
    }

    /// <summary>Reduces a suggested name to a file name safe for the temp directory.</summary>
    private static string SanitizeStem(string stem)
    {
        char[] safe = stem.Trim().Select(c =>
            char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-').ToArray();
        string collapsed = new string(safe);

        while (collapsed.Contains("--", StringComparison.Ordinal))
            collapsed = collapsed.Replace("--", "-", StringComparison.Ordinal);

        collapsed = collapsed.Trim('-');
        if (collapsed.Length > MaxStemLength)
            collapsed = collapsed[..MaxStemLength].TrimEnd('-');

        return collapsed.Length > 0 ? collapsed : "screenshot";
    }
}

/// <summary>The outcome of staging attachment bytes.</summary>
public sealed record StagedAttachmentResult
{
    /// <summary>The staged file's absolute path, or null when staging failed.</summary>
    public string? Path { get; }

    /// <summary>Why staging failed, or null on success.</summary>
    public string? Error { get; }

    private StagedAttachmentResult(string? path, string? error)
    {
        Path = path;
        Error = error;
    }

    /// <summary>Reports a file staged at the given path.</summary>
    /// <param name="path">The staged file's absolute path.</param>
    /// <returns>A successful result. Never null.</returns>
    public static StagedAttachmentResult Ok(string path) => new(path, null);

    /// <summary>Reports that staging failed.</summary>
    /// <param name="error">Why staging failed.</param>
    /// <returns>A failed result. Never null.</returns>
    public static StagedAttachmentResult Fail(string error) => new(null, error);
}
