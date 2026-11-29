using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Spondere.Client.Configuration;

namespace Spondere.Client.Mcp;

/// <summary>An MCP transport that reaches a server over standard input and output.</summary>
internal sealed class StdioMcpTransport : IMcpTransport
{
    private readonly string _startupConfig;
    private readonly ClientSettings _settings;
    private readonly ILogger<StdioMcpTransport> _logger;
    private McpClient? _client;

    /// <summary>Creates a stdio transport.</summary>
    /// <param name="startupConfig">The raw JSON launch configuration in the MCP standard command-and-arguments format.</param>
    /// <param name="settings">The client settings, used for the tool call timeout.</param>
    /// <param name="logger">The logger for the transport.</param>
    public StdioMcpTransport(string startupConfig, ClientSettings settings, ILogger<StdioMcpTransport> logger)
    {
        _startupConfig = startupConfig;
        _settings = settings;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<McpTransportResult> InitializeAsync(CancellationToken cancellationToken)
    {
        if (_client is not null)
        {
            throw new InvalidOperationException("The stdio transport is already initialized.");
        }

        if (!TryParseLaunchConfig(_startupConfig, out StdioClientTransportOptions? options, out McpTransportResult? configFailure))
        {
            return configFailure;
        }

        StdioClientTransport transport = new(options);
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
            _logger.LogWarning(ex, "MCP server initialization timed out for command {Command}", options.Command);
            return McpTransportResult.Failed(
                "MCP server initialization timed out",
                ex.Message,
                "Verify the server starts and responds quickly.");
        }
        catch (Exception ex) when (ex is McpException or IOException or InvalidOperationException)
        {
            await DisposeClientQuietlyAsync().ConfigureAwait(false);
            _logger.LogWarning(ex, "Failed to initialize MCP server for command {Command}", options.Command);
            return McpTransportResult.Failed(
                "MCP server connection failed",
                ex.Message,
                "Verify the server command and configuration.");
        }

        _logger.LogInformation("MCP initialize handshake complete for command {Command}", options.Command);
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
                "The server process may still be running. Check the server logs and stop it if needed.");
        }

        _logger.LogInformation("MCP server shut down");
        return McpTransportResult.Ok();
    }

    private bool TryParseLaunchConfig(string startupConfig, [NotNullWhen(true)] out StdioClientTransportOptions? options, [NotNullWhen(false)] out McpTransportResult? failure)
    {
        options = null;
        failure = null;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(startupConfig);
        }
        catch (JsonException ex)
        {
            failure = McpTransportResult.Failed(
                "The MCP startup configuration is not valid JSON",
                $"The configuration could not be parsed as JSON: {ex.Message}",
                "Fix the syntax of the startup config JSON (check quotes, commas, and braces) and try again.");
            return false;
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                failure = McpTransportResult.Failed(
                    "The MCP startup configuration has the wrong shape",
                    $"Expected a JSON object with 'command', 'args' and 'env' fields. Found {DescribeKind(root)}.",
                    "Edit the startup config JSON so the top level is an object, for example {\"command\": \"python\", \"args\": [\"-m\", \"my_server\"]}.");
                return false;
            }
            if (!root.TryGetProperty("command", out JsonElement commandElement) || commandElement.ValueKind != JsonValueKind.String)
            {
                string found = root.TryGetProperty("command", out JsonElement cmd) ? DescribeKind(cmd) : "nothing";
                failure = McpTransportResult.Failed(
                    "The MCP startup configuration is missing 'command'",
                    $"Expected a string field 'command' naming the program to launch. Found {found}.",
                    "Add a \"command\" field to the startup config JSON, for example \"command\": \"python\".");
                return false;
            }

            string command = commandElement.GetString()!;
            if (command.Length == 0)
            {
                failure = McpTransportResult.Failed(
                    "The MCP startup configuration has an empty 'command'",
                    "The 'command' field is present but is an empty string.",
                    "Set 'command' to the program to launch, for example \"python\" or an absolute path to the server executable.");
                return false;
            }

            List<string> args = new();
            if (root.TryGetProperty("args", out JsonElement argsElement))
            {
                if (argsElement.ValueKind != JsonValueKind.Array)
                {
                    failure = McpTransportResult.Failed(
                        "The MCP startup configuration field 'args' has the wrong type",
                        $"Expected an array of strings. Found {DescribeKind(argsElement)}.",
                        "Edit the startup config JSON and make 'args' an array of strings, for example \"args\": [\"-m\", \"my_server\"].");
                    return false;
                }
                foreach (JsonElement arg in argsElement.EnumerateArray())
                {
                    if (arg.ValueKind != JsonValueKind.String)
                    {
                        failure = McpTransportResult.Failed(
                            "The MCP startup configuration field 'args' has a non-string entry",
                            $"Expected every entry in 'args' to be a string. Found {DescribeKind(arg)}.",
                            "Edit the startup config JSON and make every entry in 'args' a string.");
                        return false;
                    }
                    args.Add(arg.GetString()!);
                }
            }

            Dictionary<string, string?> env = new();
            if (root.TryGetProperty("env", out JsonElement envElement))
            {
                if (envElement.ValueKind != JsonValueKind.Object)
                {
                    failure = McpTransportResult.Failed(
                        "The MCP startup configuration field 'env' has the wrong type",
                        $"Expected a JSON object of string key-value pairs. Found {DescribeKind(envElement)}.",
                        "Edit the startup config JSON and make 'env' an object, for example \"env\": { \"KEY\": \"value\" }.");
                    return false;
                }
                foreach (JsonProperty entry in envElement.EnumerateObject())
                {
                    env[entry.Name] = entry.Value.ValueKind == JsonValueKind.String ? entry.Value.GetString() : entry.Value.GetRawText();
                }
            }

            options = new StdioClientTransportOptions
            {
                Command = command,
                Arguments = args,
                EnvironmentVariables = env,
                InheritEnvironmentVariables = true,
                Name = command,
                StandardErrorLines = line => _logger.LogDebug("MCP server stderr: {Line}", line),
            };
            return true;
        }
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
        "The transport has no running server process. InitializeAsync must complete before this operation.",
        "Start the server first by completing the MCP initialize handshake, then try again.");

    private static string DescribeKind(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => "an object",
        JsonValueKind.Array => "an array",
        JsonValueKind.String => "a string",
        JsonValueKind.Number => "a number",
        JsonValueKind.True or JsonValueKind.False => "a boolean",
        JsonValueKind.Null => "null",
        _ => "an unknown value",
    };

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
