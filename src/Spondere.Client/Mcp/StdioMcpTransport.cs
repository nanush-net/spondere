namespace Spondere.Client.Mcp;

/// <summary>An MCP transport that reaches a server over standard input and output.</summary>
internal sealed class StdioMcpTransport : IMcpTransport
{
    private readonly string _startupConfig;
    private readonly ILogger<StdioMcpTransport> _logger;

    /// <summary>Creates a stdio transport.</summary>
    /// <param name="startupConfig">The raw JSON launch configuration in the MCP standard command-and-arguments format.</param>
    /// <param name="logger">The logger for the transport.</param>
    public StdioMcpTransport(string startupConfig, ILogger<StdioMcpTransport> logger)
    {
        _startupConfig = startupConfig;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<McpDiscoveredTool>> ListToolsAsync(CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task<McpToolCallResult> CallToolAsync(string toolName, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task ShutdownAsync(CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }
}
