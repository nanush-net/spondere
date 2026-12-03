using Spondere.Abstractions.Content;
using Spondere.Abstractions.Tools;

namespace Spondere.Client.Mcp;

/// <summary>The result of an MCP tool call.</summary>
internal sealed record McpToolCallResult
{
    /// <summary>The content parts the tool returned.</summary>
    public IReadOnlyList<ContentPayload> Content { get; }

    /// <summary>Whether the MCP server reported an error.</summary>
    public bool IsError { get; }

    /// <summary>Creates a tool call result.</summary>
    /// <param name="content">The content parts the tool returned.</param>
    /// <param name="isError">Whether the MCP server reported an error.</param>
    public McpToolCallResult(IReadOnlyList<ContentPayload> content, bool isError)
    {
        Content = content;
        IsError = isError;
    }
}
