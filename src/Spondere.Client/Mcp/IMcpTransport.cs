namespace Spondere.Client.Mcp;

/// <summary>A connection to one MCP server.</summary>
internal interface IMcpTransport
{
    /// <summary>Establishes the connection and performs the MCP initialize handshake.</summary>
    /// <param name="cancellationToken">Cancels the initialize.</param>
    Task InitializeAsync(CancellationToken cancellationToken);

    /// <summary>Lists the tools the server reports.</summary>
    /// <param name="cancellationToken">Cancels the list.</param>
    /// <returns>The tools the server reports. Never null.</returns>
    Task<IReadOnlyList<McpDiscoveredTool>> ListToolsAsync(CancellationToken cancellationToken);

    /// <summary>Calls a tool on the server.</summary>
    /// <param name="toolName">The name the server reports for the tool.</param>
    /// <param name="arguments">The arguments to pass to the tool, keyed by parameter name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The tool's result.</returns>
    Task<McpToolCallResult> CallToolAsync(string toolName, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken);

    /// <summary>Shuts the connection down.</summary>
    /// <param name="cancellationToken">Cancels the shutdown.</param>
    Task ShutdownAsync(CancellationToken cancellationToken);
}
