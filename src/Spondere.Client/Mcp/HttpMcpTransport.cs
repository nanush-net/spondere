using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Mcp;
using Spondere.Client.Services;
using Spondere.Core.Entities;

namespace Spondere.Client.Mcp;

/// <summary>An MCP transport that reaches a server over HTTP.</summary>
internal sealed class HttpMcpTransport : IMcpTransport
{
    private readonly string _serverUrl;
    private readonly McpHttpAuthConfig _authConfig;
    private readonly SecretService _secretService;
    private readonly IMcpCredentialParser _credentialParser;
    private readonly ILogger<HttpMcpTransport> _logger;

    /// <summary>Creates an HTTP transport.</summary>
    /// <param name="serverUrl">The server's base URL.</param>
    /// <param name="authConfig">The server's auth setup.</param>
    /// <param name="secretService">The credential service the raw credential JSON is read from.</param>
    /// <param name="credentialParser">The parser that turns the raw credential JSON into the standard credential shape.</param>
    /// <param name="logger">The logger for the transport.</param>
    public HttpMcpTransport(
        string serverUrl,
        McpHttpAuthConfig authConfig,
        SecretService secretService,
        IMcpCredentialParser credentialParser,
        ILogger<HttpMcpTransport> logger)
    {
        _serverUrl = serverUrl;
        _authConfig = authConfig;
        _secretService = secretService;
        _credentialParser = credentialParser;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<McpTransportResult> InitializeAsync(CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task<McpTransportResult<IReadOnlyList<McpDiscoveredTool>>> ListToolsAsync(CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task<McpTransportResult<McpToolCallResult>> CallToolAsync(string toolName, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task<McpTransportResult> ShutdownAsync(CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }
}
