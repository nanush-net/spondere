using System.Text;
using ModelContextProtocol.Protocol;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Client.Capabilities;

namespace Spondere.Client.Mcp;

/// <summary>The outcome of mapping an MCP tool call's content blocks to content parts.</summary>
/// <param name="Parts">The content parts, never empty.</param>
/// <param name="Failure">Why the tool call must fail, or null when extraction succeeded.</param>
internal readonly record struct McpContentExtraction(IReadOnlyList<ContentPayload> Parts, string? Failure);

/// <summary>Maps an MCP tool call's content blocks to structured tool result content parts.</summary>
internal static class McpContentExtractor
{
    /// <summary>Extracts the content parts from a tool call result.</summary>
    /// <remarks>
    /// Text blocks become text parts; image blocks are classified by the shared format classifier (an SVG
    /// block becomes a text part) and run through the image optimizer before they become binary parts.
    /// An image the optimizer cannot process fails the whole extraction: <see cref="McpContentExtraction.Failure"/>
    /// is set and <see cref="McpContentExtraction.Parts"/> carries a single text part saying why. Blocks of any
    /// other kind carry no part. A result with no supported blocks yields a single text part saying so,
    /// distinguishing "returned nothing" from "returned content in a format Spondere cannot carry".
    /// </remarks>
    /// <param name="result">The MCP tool call result.</param>
    /// <param name="toolName">The tool that was called, used in the fallback message.</param>
    /// <param name="imageOptimizer">The optimizer applied to image blocks.</param>
    /// <returns>The extraction outcome. Never null.</returns>
    public static McpContentExtraction Extract(CallToolResult result, string toolName, ImageOptimizer imageOptimizer)
    {
        List<ContentPayload> parts = new();
        bool sawAnyBlock = false;

        foreach (object block in result.Content)
        {
            sawAnyBlock = true;
            switch (block)
            {
                case TextContentBlock textBlock when !string.IsNullOrEmpty(textBlock.Text):
                    parts.Add(ContentPayload.FromText(textBlock.Text));
                    break;
                case ImageContentBlock imageBlock:
                    ContentPayload? imagePayload = ImageBlockToPayload(imageBlock, imageOptimizer, toolName, out string? failure);
                    if (failure is not null)
                        return new McpContentExtraction([ContentPayload.FromText(failure)], failure);
                    if (imagePayload is not null)
                        parts.Add(imagePayload);
                    break;
            }
        }

        if (parts.Count == 0)
            parts.Add(ContentPayload.FromText(sawAnyBlock
                ? $"The MCP server returned content for the tool '{toolName}' in a format Spondere cannot carry (supported: text, image)."
                : $"The MCP server returned no content for the tool '{toolName}'."));

        return new McpContentExtraction(parts, null);
    }

    /// <summary>Maps an image block through the shared classifier and the optimizer; SVG decodes as text, an unclassified type carries no part.</summary>
    /// <returns>The part, or null when the block carries no part. Sets <paramref name="failure"/> when the optimizer could not process the image.</returns>
    private static ContentPayload? ImageBlockToPayload(ImageContentBlock imageBlock, ImageOptimizer imageOptimizer, string toolName, out string? failure)
    {
        failure = null;
        ContentFormat? format = ContentClassifier.FromMimeType(imageBlock.MimeType);
        if (format is null)
            return null;

        if (format.MediaType == MediaType.Text)
            return ContentPayload.FromText(Encoding.UTF8.GetString(imageBlock.DecodedData.Span));

        ImageOptimizeResult optimized = imageOptimizer.Optimize(imageBlock.DecodedData, format.FileFormat);
        if (optimized is not { Bytes: { } optimizedBytes, FileFormat: { } optimizedFormat })
        {
            failure = $"The image returned by tool '{toolName}' could not be prepared for inference: {optimized.Error}";
            return null;
        }

        return ContentPayload.FromBinary(MediaType.Image, optimizedFormat, optimizedBytes);
    }
}
