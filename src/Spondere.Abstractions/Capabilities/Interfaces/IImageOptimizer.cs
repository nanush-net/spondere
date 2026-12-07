namespace Spondere.Abstractions.Capabilities.Interfaces;

/// <summary>Optimizes image bytes for model consumption: scaled down and re-encoded under the client's image settings.</summary>
/// <remarks>
/// Implemented by the client over its image pipeline. The tool declares this capability; the gate and the
/// per-call grant are unchanged from every other tool capability.
/// </remarks>
public interface IImageOptimizer : IToolCapability
{
    /// <summary>Optimizes one image's bytes.</summary>
    /// <param name="bytes">The image file's bytes.</param>
    /// <param name="fileFormat">The source file format without media prefix, e.g. "png".</param>
    /// <returns>The optimized bytes and their format, or the reason the image could not be decoded. Never null.</returns>
    ImageOptimizeResult Optimize(ReadOnlyMemory<byte> bytes, string fileFormat);
}

/// <summary>The outcome of optimizing one image.</summary>
/// <remarks>
/// Both <see cref="Bytes"/> and <see cref="FileFormat"/> are set on success and null on failure, so a caller that
/// holds one holds the other.
/// </remarks>
public sealed record ImageOptimizeResult
{
    /// <summary>The optimized bytes, or null when the image could not be optimized.</summary>
    public ReadOnlyMemory<byte>? Bytes { get; }

    /// <summary>The file format the optimized bytes carry, without media prefix, or null when the optimization failed.</summary>
    public string? FileFormat { get; }

    /// <summary>Why the optimization failed, or null on success.</summary>
    public string? Error { get; }

    private ImageOptimizeResult(ReadOnlyMemory<byte>? bytes, string? fileFormat, string? error)
    {
        Bytes = bytes;
        FileFormat = fileFormat;
        Error = error;
    }

    /// <summary>Reports optimized bytes.</summary>
    /// <param name="bytes">The optimized bytes, or the original bytes when no optimization was applied.</param>
    /// <param name="fileFormat">The file format the bytes carry, without media prefix.</param>
    /// <returns>A successful result. Never null.</returns>
    public static ImageOptimizeResult Ok(ReadOnlyMemory<byte> bytes, string fileFormat) => new(bytes, fileFormat, null);

    /// <summary>Reports an image that could not be optimized.</summary>
    /// <param name="error">Why the optimization failed.</param>
    /// <returns>A failed result. Never null.</returns>
    public static ImageOptimizeResult Fail(string error) => new(null, null, error);
}
