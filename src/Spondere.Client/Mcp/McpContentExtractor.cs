using ModelContextProtocol.Protocol;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Tools;

namespace Spondere.Client.Mcp;

/// <summary>Maps an MCP tool call's content blocks to structured tool result content parts.</summary>
internal static class McpContentExtractor
{
    /// <summary>Extracts the content parts from a tool call result.</summary>
    /// <remarks>
    /// Text blocks become text parts; image blocks become binary parts with the block's MIME type split into
    /// media type and file format. Blocks of any other kind carry no part. A result with no supported blocks
    /// yields a single text part saying so, distinguishing "returned nothing" from "returned content in a
    /// format Spondere cannot carry".
    /// </remarks>
    /// <param name="result">The MCP tool call result.</param>
    /// <param name="toolName">The tool that was called, used in the fallback message.</param>
    /// <returns>The content parts, never empty.</returns>
    public static IReadOnlyList<ToolResultContent> Extract(CallToolResult result, string toolName)
    {
        List<ToolResultContent> parts = new();
        bool sawAnyBlock = false;

        foreach (object block in result.Content)
        {
            sawAnyBlock = true;
            switch (block)
            {
                case TextContentBlock textBlock when !string.IsNullOrEmpty(textBlock.Text):
                    parts.Add(ToolResultContent.FromText(textBlock.Text));
                    break;
                case ImageContentBlock imageBlock:
                    parts.Add(ToolResultContent.FromBinary(
                        MediaType.Image,
                        FileFormatOf(imageBlock.MimeType),
                        imageBlock.DecodedData));
                    break;
            }
        }

        if (parts.Count == 0)
            parts.Add(ToolResultContent.FromText(sawAnyBlock
                ? $"The MCP server returned content for the tool '{toolName}' in a format Spondere cannot carry (supported: text, image)."
                : $"The MCP server returned no content for the tool '{toolName}'."));

        return parts;
    }

    private static string FileFormatOf(string mimeType)
    {
        int slash = mimeType.IndexOf('/');
        if (slash < 0 || slash == mimeType.Length - 1)
            return "bin";

        string subtype = mimeType[(slash + 1)..];
        int parameters = subtype.IndexOf(';');
        return (parameters >= 0 ? subtype[..parameters] : subtype).Trim();
    }
}
