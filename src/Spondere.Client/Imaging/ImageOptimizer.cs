using SkiaSharp;
using Spondere.Client.Configuration;

namespace Spondere.Client.Imaging;

/// <summary>Shrinks and re-encodes an image attachment before it is stored.</summary>
/// <remarks>
/// The optimizer runs at intake, before the content is hashed and stored, so the stored content, the browser's
/// preview, and the request the model receives all carry the optimized bytes.
/// An image is scaled down when its longest side exceeds <see cref="ClientSettings.AttachmentImageMaxDimension"/>,
/// preserving its aspect ratio. It is encoded as JPEG at <see cref="ClientSettings.AttachmentImageJpegQuality"/>
/// when <see cref="ClientSettings.AttachmentImageCompressToJpeg"/> is on.
/// A transparent pixel is flattened onto black, because the JPEG format carries no alpha channel.
/// An image that needs neither change keeps its original bytes and format.
/// A file that cannot be decoded is an expected outcome and comes back as a failed result, not an exception.
/// </remarks>
public sealed class ImageOptimizer
{
    private readonly ClientSettings _settings;

    /// <summary>Creates an optimizer with the client's image settings.</summary>
    /// <param name="settings">The client's configuration.</param>
    public ImageOptimizer(ClientSettings settings) => _settings = settings;

    /// <summary>Optimizes one image's bytes.</summary>
    /// <param name="bytes">The image file's bytes.</param>
    /// <param name="fileFormat">The source file format without media prefix, e.g. "png".</param>
    /// <returns>The optimized bytes and their format, or the reason the image could not be decoded. Never null.</returns>
    public ImageOptimizeResult Optimize(ReadOnlyMemory<byte> bytes, string fileFormat)
    {
        bool compress = _settings.AttachmentImageCompressToJpeg;
        int maxDimension = _settings.AttachmentImageMaxDimension;

        if (!compress && maxDimension <= 0)
            return ImageOptimizeResult.Ok(bytes, fileFormat);

        using SKData sourceData = SKData.CreateCopy(bytes.Span);
        using SKImage? source = SKImage.FromEncodedData(sourceData);
        if (source is null)
            return ImageOptimizeResult.Fail(
                "The image could not be decoded; it may be corrupt or use an encoding this machine does not support.");

        (int width, int height) = TargetSize(source.Width, source.Height, maxDimension);
        if (width == source.Width && height == source.Height && !compress)
            return ImageOptimizeResult.Ok(bytes, fileFormat);

        using SKBitmap target = new(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (SKCanvas canvas = new(target))
        {
            canvas.Clear(SKColors.Black);
            canvas.DrawImage(
                source,
                new SKRect(0, 0, width, height),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        (SKEncodedImageFormat encoder, string outputFormat) = compress
            ? (SKEncodedImageFormat.Jpeg, "jpg")
            : EncodingFor(fileFormat);
        int quality = compress ? Math.Clamp(_settings.AttachmentImageJpegQuality, 1, 100) : 100;

        using SKImage targetImage = SKImage.FromBitmap(target);
        using SKData? encoded = targetImage.Encode(encoder, quality);
        if (encoded is null)
            return ImageOptimizeResult.Fail($"The image could not be encoded as {outputFormat}.");

        return ImageOptimizeResult.Ok(encoded.ToArray(), outputFormat);
    }

    /// <summary>Computes the scaled size that fits the dimension cap.</summary>
    /// <param name="width">The source width in pixels.</param>
    /// <param name="height">The source height in pixels.</param>
    /// <param name="maxDimension">The cap on the longest side. 0 disables the scaling.</param>
    /// <returns>The source size when it fits the cap; the scaled size, at least one pixel per side, otherwise.</returns>
    private static (int Width, int Height) TargetSize(int width, int height, int maxDimension)
    {
        int longestSide = Math.Max(width, height);
        if (maxDimension <= 0 || longestSide <= maxDimension)
            return (width, height);

        double scale = (double)maxDimension / longestSide;
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>Chooses the encoder a scaled image is written with when the JPEG path is off.</summary>
    /// <remarks>
    /// The image keeps its own format family. A format with no encoder of its own, such as GIF, is written as PNG,
    /// which preserves every pixel of the frame that was decoded.
    /// </remarks>
    /// <param name="fileFormat">The source file format without media prefix.</param>
    /// <returns>The encoder and the file format the encoded bytes carry.</returns>
    private static (SKEncodedImageFormat Encoder, string FileFormat) EncodingFor(string fileFormat) =>
        fileFormat.ToLowerInvariant() switch
        {
            "jpg" or "jpeg" => (SKEncodedImageFormat.Jpeg, "jpg"),
            "webp" => (SKEncodedImageFormat.Webp, "webp"),
            _ => (SKEncodedImageFormat.Png, "png")
        };
}

/// <summary>The outcome of optimizing one image's bytes.</summary>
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
    public static ImageOptimizeResult Ok(ReadOnlyMemory<byte> bytes, string fileFormat) =>
        new(bytes, fileFormat, null);

    /// <summary>Reports an image that could not be optimized.</summary>
    /// <param name="error">What failed and why.</param>
    /// <returns>A failed result. Never null.</returns>
    public static ImageOptimizeResult Fail(string error) => new(null, null, error);
}
