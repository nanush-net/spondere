using System.Text;
using ModelContextProtocol.Protocol;
using Spondere.Abstractions.Content;

namespace Spondere.Client.Mcp;

/// <summary>Maps an MCP tool call's content blocks to structured tool result content parts.</summary>
internal static class McpContentExtractor
{
    /// <summary>Extracts the content parts from a tool call result.</summary>
    /// <remarks>
    /// Text blocks become text parts; image blocks are classified by the shared format classifier (an SVG
    /// block becomes a text part; an unclassified MIME type carries no part). Blocks of any other kind carry
    /// no part. A result with no supported blocks yields a single text part saying so, distinguishing
    /// "returned nothing" from "returned content in a format Spondere cannot carry".
    /// </remarks>
    /// <param name="result">The MCP tool call result.</param>
    /// <param name="toolName">The tool that was called, used in the fallback message.</param>
    /// <returns>The content parts, never empty.</returns>
    public static IReadOnlyList<ContentPayload> Extract(CallToolResult result, string toolName)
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
                    if (ImageBlockToPayload(imageBlock) is { } imagePayload)
                        parts.Add(imagePayload);
                    break;
            }
        }

        if (parts.Count == 0)
            parts.Add(ContentPayload.FromText(sawAnyBlock
                ? $"The MCP server returned content for the tool '{toolName}' in a format Spondere cannot carry (supported: text, image)."
                : $"The MCP server returned no content for the tool '{toolName}'."));

        return parts;
    }

    /// <summary>Maps an image block through the shared classifier; SVG decodes as text, an unclassified type carries no part.</summary>
    /// <returns>The part, or null when the block's MIME type is not classified.</returns>
    private static ContentPayload? ImageBlockToPayload(ImageContentBlock imageBlock)
    {
        ContentFormat? format = ContentClassifier.FromMimeType(imageBlock.MimeType);
        if (format is null)
            return null;

        return format.MediaType == MediaType.Text
            ? ContentPayload.FromText(Encoding.UTF8.GetString(imageBlock.DecodedData.Span))
            : ContentPayload.FromBinary(format.MediaType, format.FileFormat, imageBlock.DecodedData);
    }
}
