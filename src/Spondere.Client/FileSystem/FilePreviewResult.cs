namespace Spondere.Client.FileSystem;

/// <summary>The outcome of generating one file's preview.</summary>
/// <remarks>
/// Either <see cref="Preview"/> is set or <see cref="Error"/> is, never both.
/// </remarks>
public sealed record FilePreviewResult
{
    /// <summary>The generated preview, or null when the preview failed.</summary>
    public FilePreview? Preview { get; }

    /// <summary>Why the preview failed, or null on success.</summary>
    public string? Error { get; }

    private FilePreviewResult(FilePreview? preview, string? error)
    {
        Preview = preview;
        Error = error;
    }

    /// <summary>A preview that was generated.</summary>
    /// <param name="preview">The generated preview.</param>
    /// <returns>A successful result. Never null.</returns>
    public static FilePreviewResult Ok(FilePreview preview) => new(preview, null);

    /// <summary>A preview that failed.</summary>
    /// <param name="error">Why the preview failed.</param>
    /// <returns>A failed result. Never null.</returns>
    public static FilePreviewResult Fail(string error) => new(null, error);
}
