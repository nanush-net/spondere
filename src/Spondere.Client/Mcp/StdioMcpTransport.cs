using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Spondere.Client.Mcp;

/// <summary>An MCP transport that reaches a server over standard input and output.</summary>
internal sealed class StdioMcpTransport : IMcpTransport
{
    private readonly string _startupConfig;
    private readonly ILogger<StdioMcpTransport> _logger;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private Process? _process;
    private StreamWriter? _stdin;
    private StreamReader? _stdout;
    private int _nextRequestId;

    /// <summary>Creates a stdio transport.</summary>
    /// <param name="startupConfig">The raw JSON launch configuration in the MCP standard command-and-arguments format.</param>
    /// <param name="logger">The logger for the transport.</param>
    public StdioMcpTransport(string startupConfig, ILogger<StdioMcpTransport> logger)
    {
        _startupConfig = startupConfig;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<McpTransportResult> InitializeAsync(CancellationToken cancellationToken)
    {
        if (_process is not null)
        {
            throw new InvalidOperationException("The stdio transport is already initialized.");
        }

        if (!TryParseLaunchConfig(_startupConfig, out StdioLaunchConfig? config, out McpTransportResult? configFailure))
        {
            return configFailure;
        }

        Process process = new() { StartInfo = BuildStartInfo(config) };
        try
        {
            if (!process.Start())
            {
                process.Dispose();
                return McpTransportResult.Failed(
                    $"The MCP server '{config.Command}' could not be started",
                    $"The operating system reported that the process '{config.Command}' did not start.",
                    "Check that the command exists on this machine and is executable, then try again.");
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            process.Dispose();
            _logger.LogWarning(ex, "Failed to start MCP server process for command {Command}", config.Command);
            return McpTransportResult.Failed(
                $"The MCP server '{config.Command}' could not be started",
                $"The operating system reported: {ex.Message}",
                "Check that the command is installed and on the PATH (or an absolute path), and that any required arguments are correct.");
        }

        _process = process;
        _ = DrainStandardErrorAsync(process, CancellationToken.None);
        _stdin = process.StandardInput;
        _stdout = process.StandardOutput;
        _logger.LogInformation("MCP server process {ProcessId} spawned for command {Command}", process.Id, config.Command);

        McpTransportResult<JsonDocument> initializeResult = await SendRequestAsync(
            "initialize",
            new Dictionary<string, object?>
            {
                ["protocolVersion"] = "2026-07-28",
                ["capabilities"] = new Dictionary<string, object?>(),
                ["clientInfo"] = new Dictionary<string, object?>
                {
                    ["name"] = "Spondere",
                    ["version"] = "0.1.0",
                },
            },
            cancellationToken).ConfigureAwait(false);

        if (!initializeResult.Success)
        {
            McpTransportResult failure = ToFailure(initializeResult, "The MCP server did not complete the initialize handshake");
            await TerminateProcessAsync(process, CancellationToken.None).ConfigureAwait(false);
            _process = null;
            _stdin = null;
            _stdout = null;
            return failure;
        }

        using (initializeResult.Value)
        {
            McpTransportResult notified = await SendNotificationAsync("notifications/initialized", cancellationToken).ConfigureAwait(false);
            if (!notified.Success)
            {
                await TerminateProcessAsync(process, CancellationToken.None).ConfigureAwait(false);
                _process = null;
                _stdin = null;
                _stdout = null;
                return notified;
            }
        }

        _logger.LogInformation("MCP initialize handshake complete for process {ProcessId}", process.Id);
        return McpTransportResult.Ok();
    }

    /// <inheritdoc />
    public async Task<McpTransportResult<IReadOnlyList<McpDiscoveredTool>>> ListToolsAsync(CancellationToken cancellationToken)
    {
        if (!IsInitialized())
        {
            return NotInitialized<IReadOnlyList<McpDiscoveredTool>>();
        }

        McpTransportResult<JsonDocument> responseResult = await SendRequestAsync("tools/list", requestParams: null, cancellationToken).ConfigureAwait(false);
        if (!responseResult.Success)
        {
            return ToFailure<IReadOnlyList<McpDiscoveredTool>>(responseResult, "The MCP server did not list its tools");
        }

        using JsonDocument response = responseResult.Value!;
        if (!response.RootElement.TryGetProperty("result", out JsonElement result)
            || !result.TryGetProperty("tools", out JsonElement toolsElement)
            || toolsElement.ValueKind != JsonValueKind.Array)
        {
            return McpTransportResult<IReadOnlyList<McpDiscoveredTool>>.Failed(
                "The MCP server returned a malformed tools/list response",
                "Expected a JSON-RPC result object with a 'tools' array. The response did not contain one.",
                "Check that the server implements the MCP tools/list method and returns a 'tools' array. If it does, report this response to the server's author.");
        }

        List<McpDiscoveredTool> tools = new();
        foreach (JsonElement tool in toolsElement.EnumerateArray())
        {
            string name = tool.TryGetProperty("name", out JsonElement nameElement) ? nameElement.GetString() ?? string.Empty : string.Empty;
            string description = tool.TryGetProperty("description", out JsonElement descriptionElement) ? descriptionElement.GetString() ?? string.Empty : string.Empty;
            JsonElement inputSchema = tool.TryGetProperty("inputSchema", out JsonElement schemaElement)
                ? schemaElement.Clone()
                : EmptyObjectSchema();
            tools.Add(new McpDiscoveredTool(name, description, inputSchema));
        }

        _logger.LogInformation("MCP server reported {ToolCount} tools", tools.Count);
        return McpTransportResult<IReadOnlyList<McpDiscoveredTool>>.Ok(tools);
    }

    /// <inheritdoc />
    public Task<McpTransportResult<McpToolCallResult>> CallToolAsync(string toolName, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public async Task<McpTransportResult> ShutdownAsync(CancellationToken cancellationToken)
    {
        Process? process = _process;
        if (process is null)
        {
            return McpTransportResult.Ok();
        }

        McpTransportResult? handshakeFailure = null;
        OperationCanceledException? cancelled = null;
        try
        {
            McpTransportResult<JsonDocument> shutdownResult = await SendRequestAsync("shutdown", requestParams: null, cancellationToken).ConfigureAwait(false);
            if (shutdownResult.Success)
            {
                shutdownResult.Value!.Dispose();
                _logger.LogInformation("MCP shutdown handshake complete for process {ProcessId}", process.Id);
            }
            else
            {
                handshakeFailure = ToFailure(shutdownResult, "The MCP server did not acknowledge the shutdown request");
                _logger.LogWarning("MCP shutdown handshake failed for process {ProcessId}; terminating the process", process.Id);
            }
        }
        catch (OperationCanceledException ex)
        {
            cancelled = ex;
            _logger.LogWarning("MCP shutdown handshake was cancelled for process {ProcessId}; terminating the process", process.Id);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            handshakeFailure = McpTransportResult.Failed(
                "The MCP server did not acknowledge the shutdown request",
                $"The shutdown request failed: {ex.Message}",
                "The server process was terminated anyway. Check the server logs if it did not shut down cleanly.");
            _logger.LogWarning(ex, "MCP shutdown handshake failed for process {ProcessId}; terminating the process", process.Id);
        }

        await TerminateProcessAsync(process, CancellationToken.None).ConfigureAwait(false);
        _process = null;
        _stdin = null;
        _stdout = null;
        _logger.LogInformation("MCP server process {ProcessId} shut down", process.Id);

        if (cancelled is not null)
        {
            throw cancelled;
        }
        return handshakeFailure ?? McpTransportResult.Ok();
    }

    private static ProcessStartInfo BuildStartInfo(StdioLaunchConfig config)
    {
        ProcessStartInfo startInfo = new()
        {
            FileName = config.Command,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (string arg in config.Args)
        {
            startInfo.ArgumentList.Add(arg);
        }
        foreach (KeyValuePair<string, string> env in config.Env)
        {
            startInfo.Environment[env.Key] = env.Value;
        }
        return startInfo;
    }

    private static JsonElement EmptyObjectSchema()
    {
        using JsonDocument document = JsonDocument.Parse("{}");
        return document.RootElement.Clone();
    }

    private static bool TryParseLaunchConfig(string startupConfig, [NotNullWhen(true)] out StdioLaunchConfig? config, [NotNullWhen(false)] out McpTransportResult? failure)
    {
        config = null;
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

            Dictionary<string, string> env = new();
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
                    env[entry.Name] = entry.Value.ValueKind == JsonValueKind.String ? entry.Value.GetString()! : entry.Value.GetRawText();
                }
            }

            config = new StdioLaunchConfig(command, args, env);
            return true;
        }
    }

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

    private async Task<McpTransportResult<JsonDocument>> SendRequestAsync(string method, object? requestParams, CancellationToken cancellationToken)
    {
        int id = Interlocked.Increment(ref _nextRequestId);
        Dictionary<string, object?> message = new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = method,
        };
        if (requestParams is not null)
        {
            message["params"] = requestParams;
        }

        McpTransportResult writeResult = await WriteMessageAsync(message, cancellationToken).ConfigureAwait(false);
        if (!writeResult.Success)
        {
            return McpTransportResult<JsonDocument>.Failed(writeResult.Summary!, writeResult.Detail!, writeResult.ResolutionTip!);
        }

        while (true)
        {
            string? line;
            try
            {
                line = await ReadLineAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (IOException ex)
            {
                return McpTransportResult<JsonDocument>.Failed(
                    $"The MCP server stopped responding during '{method}'",
                    $"Reading from the server's output stream failed: {ex.Message}",
                    "Check that the MCP server process is still running and did not crash. Its stderr output is logged at debug level.");
            }

            if (line is null)
            {
                return McpTransportResult<JsonDocument>.Failed(
                    $"The MCP server closed its output during '{method}'",
                    "Expected a JSON-RPC response line on the server's stdout. The server closed the stream instead, which usually means it exited or crashed.",
                    "Check that the command in the startup config launches a working MCP stdio server and that it stays running. Its stderr output is logged at debug level.");
            }
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            JsonDocument response;
            try
            {
                response = JsonDocument.Parse(line);
            }
            catch (JsonException)
            {
                return McpTransportResult<JsonDocument>.Failed(
                    $"The MCP server sent a malformed response to '{method}'",
                    "Expected a single line of JSON-RPC. The line received was not valid JSON.",
                    "Check that the server speaks MCP over stdio (newline-delimited JSON-RPC) and does not print non-JSON output such as logs to stdout.");
            }

            if (!response.RootElement.TryGetProperty("id", out JsonElement idElement) || idElement.ValueKind != JsonValueKind.Number || idElement.GetInt32() != id)
            {
                response.Dispose();
                continue;
            }
            if (response.RootElement.TryGetProperty("error", out JsonElement errorElement))
            {
                string errorMessage = errorElement.TryGetProperty("message", out JsonElement messageElement)
                    ? messageElement.GetString() ?? "unknown error"
                    : errorElement.GetRawText();
                response.Dispose();
                return McpTransportResult<JsonDocument>.Failed(
                    $"The MCP server reported an error for '{method}'",
                    $"The server returned a JSON-RPC error: {errorMessage}",
                    "Check the server's documentation and logs for this method. The request may not be supported by this server version.");
            }
            return McpTransportResult<JsonDocument>.Ok(response);
        }
    }

    private async Task<McpTransportResult> SendNotificationAsync(string method, CancellationToken cancellationToken)
    {
        Dictionary<string, object?> message = new()
        {
            ["jsonrpc"] = "2.0",
            ["method"] = method,
        };
        return await WriteMessageAsync(message, cancellationToken).ConfigureAwait(false);
    }

    private async Task<McpTransportResult> WriteMessageAsync(Dictionary<string, object?> message, CancellationToken cancellationToken)
    {
        if (_stdin is null)
        {
            throw new InvalidOperationException("The MCP transport is not initialized.");
        }

        string payload = JsonSerializer.Serialize(message);
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _stdin.WriteLineAsync(payload.AsMemory(), cancellationToken).ConfigureAwait(false);
            await _stdin.FlushAsync(cancellationToken).ConfigureAwait(false);
            return McpTransportResult.Ok();
        }
        catch (IOException ex)
        {
            return McpTransportResult.Failed(
                "The MCP server could not be reached",
                $"Writing to the server's input stream failed: {ex.Message}",
                "Check that the MCP server process is still running. If it exited, restart it and try again.");
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        StreamReader stdout = _stdout ?? throw new InvalidOperationException("The MCP transport is not initialized.");
        return await stdout.ReadLineAsync(cancellationToken).ConfigureAwait(false);
    }

    private bool IsInitialized() => _process is not null && _stdin is not null && _stdout is not null;

    private static McpTransportResult<T> NotInitialized<T>() => McpTransportResult<T>.Failed(
        "The MCP server is not connected",
        "The transport has no running server process. InitializeAsync must complete before this operation.",
        "Start the server first by completing the MCP initialize handshake, then try again.");

    private static McpTransportResult ToFailure(McpTransportResult source, string summary) =>
        McpTransportResult.Failed(summary, source.Detail ?? source.Summary ?? "Unknown error.", source.ResolutionTip ?? "Check the MCP server logs and try again.");

    private static McpTransportResult<T> ToFailure<T>(McpTransportResult source, string summary) =>
        McpTransportResult<T>.Failed(summary, source.Detail ?? source.Summary ?? "Unknown error.", source.ResolutionTip ?? "Check the MCP server logs and try again.");

    private async Task TerminateProcessAsync(Process process, CancellationToken cancellationToken)
    {
        try
        {
            if (!process.HasExited)
            {
                try { _stdin?.Close(); } catch (IOException) { }
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                    }
                }
            }
        }
        finally
        {
            process.Dispose();
        }
    }

    private async Task DrainStandardErrorAsync(Process process, CancellationToken cancellationToken)
    {
        try
        {
            string? line = await process.StandardError.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            while (line is not null)
            {
                _logger.LogDebug("MCP server stderr: {Line}", line);
                line = await process.StandardError.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException)
        {
            _logger.LogDebug(ex, "MCP server stderr drain stopped for process {ProcessId}", process.Id);
        }
    }

    private sealed record StdioLaunchConfig
    {
        public string Command { get; }
        public IReadOnlyList<string> Args { get; }
        public IReadOnlyDictionary<string, string> Env { get; }

        public StdioLaunchConfig(string command, IReadOnlyList<string> args, IReadOnlyDictionary<string, string> env)
        {
            Command = command;
            Args = args;
            Env = env;
        }
    }
}
