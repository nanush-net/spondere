using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Spondere.Client.Configuration;
using Spondere.Client.Services;
using Spondere.Core.Entities;

namespace Spondere.Client.Mcp;

/// <summary>An MCP transport that reaches a server over HTTP.</summary>
internal sealed class HttpMcpTransport : IMcpTransport
{
    private readonly string _serverUrl;
    private readonly McpHttpAuthConfig _authConfig;
    private readonly SecretService _secretService;
    private readonly ClientSettings _settings;
    private readonly ILogger<HttpMcpTransport> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private McpClient? _client;

    /// <summary>Creates an HTTP transport.</summary>
    /// <param name="serverUrl">The server's base URL.</param>
    /// <param name="authConfig">The server's auth setup.</param>
    /// <param name="secretService">The credential service the token-injecting handler reads from.</param>
    /// <param name="settings">The client settings, used for the tool call timeout.</param>
    /// <param name="loggerFactory">The factory used to create loggers for the transport and the token handler.</param>
    /// <param name="logger">The logger for the transport.</param>
    public HttpMcpTransport(
        string serverUrl,
        McpHttpAuthConfig authConfig,
        SecretService secretService,
        ClientSettings settings,
        ILoggerFactory loggerFactory,
        ILogger<HttpMcpTransport> logger)
    {
        _serverUrl = serverUrl;
        _authConfig = authConfig;
        _secretService = secretService;
        _settings = settings;
        _loggerFactory = loggerFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<McpTransportResult> InitializeAsync(CancellationToken cancellationToken)
    {
        if (_client is not null)
        {
            throw new InvalidOperationException("The HTTP transport is already initialized.");
        }

        McpTokenDelegatingHandler tokenHandler = new(_secretService, _authConfig.SecretKey, _loggerFactory.CreateLogger<McpTokenDelegatingHandler>())
        {
            InnerHandler = new HttpClientHandler(),
        };
        HttpClient httpClient = new(tokenHandler, disposeHandler: true);

        HttpClientTransportOptions transportOptions = new()
        {
            Endpoint = new Uri(_serverUrl),
            TransportMode = HttpTransportMode.StreamableHttp,
            Name = _serverUrl,
        };

        HttpClientTransport transport = new(transportOptions, httpClient, _loggerFactory, ownsHttpClient: true);
        McpClientOptions clientOptions = new()
        {
            ClientInfo = new Implementation { Name = "Spondere", Version = "0.1.0" },
        };

        try
        {
            _client = await McpClient.CreateAsync(transport, clientOptions, loggerFactory: null, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await DisposeClientQuietlyAsync().ConfigureAwait(false);
            return McpTransportResult.Failed(
                "The MCP server initialization was cancelled",
                "Cancelled by user request.",
                "");
        }
        catch (TimeoutException ex)
        {
            await DisposeClientQuietlyAsync().ConfigureAwait(false);
            _logger.LogWarning(ex, "MCP server initialization timed out for {ServerUrl}", _serverUrl);
            return McpTransportResult.Failed(
                "MCP server initialization timed out",
                ex.Message,
                "Verify the server starts and responds quickly.");
        }
        catch (Exception ex) when (ex is McpException or IOException or InvalidOperationException)
        {
            await DisposeClientQuietlyAsync().ConfigureAwait(false);
            _logger.LogWarning(ex, "Failed to initialize MCP server for {ServerUrl}", _serverUrl);
            return McpTransportResult.Failed(
                "MCP server connection failed",
                ex.Message,
                "Verify the server URL and credentials, then try again.");
        }

        _logger.LogInformation("MCP initialize handshake complete for {ServerUrl}", _serverUrl);
        return McpTransportResult.Ok();
    }

    /// <inheritdoc />
    public async Task<McpTransportResult<IReadOnlyList<McpDiscoveredTool>>> ListToolsAsync(CancellationToken cancellationToken)
    {
        if (!IsInitialized())
        {
            return NotInitialized<IReadOnlyList<McpDiscoveredTool>>();
        }

        IList<McpClientTool> tools;
        try
        {
            tools = await _client!.ListToolsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return McpTransportResult<IReadOnlyList<McpDiscoveredTool>>.Failed(
                "MCP tool discovery was cancelled",
                "Cancelled by user request.",
                "");
        }
        catch (Exception ex) when (ex is McpException or IOException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Failed to list tools from the MCP server");
            return McpTransportResult<IReadOnlyList<McpDiscoveredTool>>.Failed(
                "The MCP server did not list its tools",
                ex.Message,
                "Check the server configuration and try again.");
        }

        List<McpDiscoveredTool> discovered = new(tools.Count);
        foreach (McpClientTool tool in tools)
        {
            JsonElement schema = tool.JsonSchema.ValueKind == JsonValueKind.Undefined
                ? EmptyObjectSchema()
                : tool.JsonSchema.Clone();
            discovered.Add(new McpDiscoveredTool(tool.Name, tool.Description ?? string.Empty, schema));
        }

        _logger.LogInformation("MCP server reported {ToolCount} tools", discovered.Count);
        return McpTransportResult<IReadOnlyList<McpDiscoveredTool>>.Ok(discovered);
    }

    /// <inheritdoc />
    public async Task<McpTransportResult<McpToolCallResult>> CallToolAsync(string toolName, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken)
    {
        if (!IsInitialized())
        {
            return NotInitialized<McpToolCallResult>();
        }

        int timeoutSeconds = _settings.McpToolCallTimeoutSeconds;
        using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        CallToolResult result;
        try
        {
            result = await _client!.CallToolAsync(toolName, arguments, cancellationToken: timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return McpTransportResult<McpToolCallResult>.Failed(
                "MCP tool call was cancelled",
                "Cancelled by user request.",
                "");
        }
        catch (OperationCanceledException)
        {
            return McpTransportResult<McpToolCallResult>.Failed(
                "MCP tool call timed out",
                $"The server did not respond within {timeoutSeconds}s.",
                "Check server load or increase the timeout in settings.");
        }
        catch (Exception ex) when (ex is McpException)
        {
            return McpTransportResult<McpToolCallResult>.Failed(
                "MCP server returned an error",
                ex.Message,
                "Check the server configuration and try again.");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            return McpTransportResult<McpToolCallResult>.Failed(
                "MCP server connection failed",
                ex.Message,
                "Verify the server is running and reachable.");
        }

        string content = ExtractTextContent(result, toolName);
        bool isError = result.IsError ?? false;
        return McpTransportResult<McpToolCallResult>.Ok(new McpToolCallResult(content, isError));
    }

    /// <inheritdoc />
    public async Task<McpTransportResult> ShutdownAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        McpClient? client = _client;
        if (client is null)
        {
            return McpTransportResult.Ok();
        }

        _client = null;
        try
        {
            await client.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is McpException or IOException or InvalidOperationException or ObjectDisposedException)
        {
            _logger.LogWarning(ex, "MCP server shutdown did not complete cleanly");
            return McpTransportResult.Failed(
                "The MCP server did not shut down cleanly",
                ex.Message,
                "Check the server logs and try again.");
        }

        _logger.LogInformation("MCP server shut down");
        return McpTransportResult.Ok();
    }

    private static JsonElement EmptyObjectSchema()
    {
        using JsonDocument document = JsonDocument.Parse("{}");
        return document.RootElement.Clone();
    }

    private string ExtractTextContent(CallToolResult result, string toolName)
    {
        List<string> texts = new();
        foreach (object block in result.Content)
        {
            if (block is TextContentBlock textBlock && !string.IsNullOrEmpty(textBlock.Text))
            {
                texts.Add(textBlock.Text);
            }
        }

        return texts.Count > 0
            ? string.Join("\n", texts)
            : $"The MCP server returned no text content for the tool '{toolName}'.";
    }

    private bool IsInitialized() => _client is not null;

    private static McpTransportResult<T> NotInitialized<T>() => McpTransportResult<T>.Failed(
        "The MCP server is not connected",
        "The transport has no connection to the server. InitializeAsync must complete before this operation.",
        "Start the server first by completing the MCP initialize handshake, then try again.");

    private async Task DisposeClientQuietlyAsync()
    {
        McpClient? client = _client;
        _client = null;
        if (client is null)
        {
            return;
        }

        try
        {
            await client.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is McpException or IOException or InvalidOperationException or ObjectDisposedException)
        {
            _logger.LogDebug(ex, "MCP client dispose after a failed initialize did not complete cleanly");
        }
    }
}