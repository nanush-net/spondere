namespace Spondere.Core.Entities;

/// <summary>The transport an MCP server is reached over.</summary>
public enum McpTransportType
{
    /// <summary>The server is a local process reached over standard input and output.</summary>
    Stdio = 0,

    /// <summary>The server is an HTTP endpoint reached over the network.</summary>
    Http = 1,
}
