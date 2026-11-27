namespace Spondere.Client.Mcp;

/// <summary>The result of an MCP tool call.</summary>
internal sealed record McpToolCallResult
{
    /// <summary>The text content the tool returned.</summary>
    public string Content { get; }

    /// <summary>Whether the MCP server reported an error.</summary>
    public bool IsError { get; }

    /// <summary>Creates a tool call result.</summary>
    /// <param name="content">The text content the tool returned.</param>
    /// <param name="isError">Whether the MCP server reported an error.</param>
    public McpToolCallResult(string content, bool isError)
    {
        Content = content;
        IsError = isError;
    }
}
