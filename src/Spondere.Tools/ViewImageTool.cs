using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

public class ViewImageTool : ITool
{
    private readonly long _maxAttachmentFileSizeBytes;

    /// <summary>Creates the tool.</summary>
    /// <param name="maxAttachmentFileSizeBytes">The size cap for a file read into the model's context, in bytes.</param>
    public ViewImageTool(long maxAttachmentFileSizeBytes)
    {
        _maxAttachmentFileSizeBytes = maxAttachmentFileSizeBytes;
    }

    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "view_image",
        DisplayName: "View Image",
        Description: "View an image file (jpg, png, gif, webp)",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The path of the image file", typeof(string).FullName!, true, ResourceTypes.Path, "read")
        ],
        Category: "Filesystem",
        Capabilities: Capability.Use<IFileSystemAccess, IImageOptimizer>()
        );

    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetRequired("path", out string path);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (!toolContext.TryGetCapability(out IFileSystemAccess? fsAccess))
            return ToolResult.Fail("could not get the FileSystemAccess capability");

        if (!toolContext.TryGetCapability(out IImageOptimizer? imageOptimizer))
            return ToolResult.Fail("could not get the ImageOptimizer capability");

        FSAccessResult<FileSystemStatResult> statResult = await fsAccess!.StatAsync(path, cancellationToken);
        if (statResult.Outcome != FSAccessOutcome.Succeeded || statResult.Value is null)
            return ToolResult.Fail(statResult.Message);

        FileSystemStatResult stat = statResult.Value;
        if (stat.Kind != FileSystemEntryKind.File)
            return ToolResult.Fail($"'{path}' is not a file.");

        if (stat.Size > _maxAttachmentFileSizeBytes)
            return ToolResult.Fail($"The file '{path}' is {stat.Size} bytes; images are limited to {_maxAttachmentFileSizeBytes} bytes.");

        ContentFormat? format = ContentClassifier.FromExtension(Path.GetExtension(path));
        if (format is null or { MediaType: not MediaType.Image })
            return ToolResult.Fail(
                $"'{path}' is not a supported image type. Supported: png, jpg, jpeg, gif, webp.");

        FSAccessResult<ReadOnlyMemory<byte>> readResult = await fsAccess.ReadAsync(path, cancellationToken: cancellationToken);
        if (readResult.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(readResult.Message);

        ImageOptimizeResult optimized = imageOptimizer!.Optimize(readResult.Value, format.FileFormat);
        if (optimized is not { Bytes: { } bytes, FileFormat: { } optimizedFormat })
            return ToolResult.Fail(optimized.Error!);

        return ToolResult.Success([ContentPayload.FromBinary(MediaType.Image, optimizedFormat, bytes, Path.GetFileName(path))]);
    }
}
