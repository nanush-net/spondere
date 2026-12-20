using Microsoft.Extensions.Hosting;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Auth;
using Spondere.Client.Capabilities;
using Spondere.Client.Configuration;
using Spondere.Client.Registries;
using Spondere.Client.Services;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Mcp;

/// <summary>Brings the configured MCP servers up and registers their tools with the tool registry.</summary>
public sealed class McpClientManager : IHostedService
{
    private readonly AuthService _authService;
    private readonly IEntityStore<McpServerDefinition> _serverStore;
    private readonly IEntityStore<McpToolDefinition> _toolStore;
    private readonly ToolRegistry _toolRegistry;
    private readonly SecretService _secretService;
    private readonly ClientSettings _settings;
    private readonly ImageOptimizer _imageOptimizer;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<McpClientManager> _logger;
    private readonly Dictionary<string, IMcpTransport> _transports = new();
    private readonly Dictionary<string, Dictionary<string, string>> _serverTools = new();
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    /// <summary>Creates the manager.</summary>
    /// <param name="authService">The auth service whose sign-in event triggers server startup.</param>
    /// <param name="serverStore">The store holding the configured MCP servers.</param>
    /// <param name="toolStore">The store holding the discovered MCP tool definitions.</param>
    /// <param name="toolRegistry">The registry the discovered tools are registered in.</param>
    /// <param name="secretService">The credential service the raw credential JSON is read from.</param>
    /// <param name="settings">The client settings, passed to the transports.</param>
    /// <param name="imageOptimizer">The optimizer applied to images in MCP tool results.</param>
    /// <param name="loggerFactory">The factory used to create loggers for the transports.</param>
    /// <param name="logger">The logger for the manager.</param>
    internal McpClientManager(
        AuthService authService,
        IEntityStore<McpServerDefinition> serverStore,
        IEntityStore<McpToolDefinition> toolStore,
        ToolRegistry toolRegistry,
        SecretService secretService,
        ClientSettings settings,
        ImageOptimizer imageOptimizer,
        ILoggerFactory loggerFactory,
        ILogger<McpClientManager> logger)
    {
        _authService = authService;
        _serverStore = serverStore;
        _toolStore = toolStore;
        _toolRegistry = toolRegistry;
        _secretService = secretService;
        _settings = settings;
        _imageOptimizer = imageOptimizer;
        _loggerFactory = loggerFactory;
        _logger = logger;
    }

    /// <summary>Brings the enabled MCP servers up and registers their tools.</summary>
    /// <remarks>
    /// Fetches the server definitions, filters to the enabled ones, and starts each. Failures are logged and
    /// skipped; one failing server does not block the rest.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the startup.</param>
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<McpServerDefinition> servers = await _serverStore.ListAsync(null, cancellationToken);
        foreach (McpServerDefinition server in servers.Where(s => s.Enabled))
        {
            await _semaphore.WaitAsync(cancellationToken);
            try
            {
                McpTransportResult result = await StartAndRegisterAsync(server.Id, cancellationToken);
                if (!result.Success)
                {
                    _logger.LogWarning("MCP server {ServerId} failed to start: {Summary} - {Detail}", server.Id, result.Summary, result.Detail);
                }
            }
            finally
            {
                _semaphore.Release();
            }
        }
    }

    /// <summary>Shuts the MCP servers down.</summary>
    /// <remarks>Shuts every active transport down, then clears the tracked state. Failures are logged and skipped.</remarks>
    /// <param name="cancellationToken">Cancels the shutdown.</param>
    public async Task ShutdownAsync(CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            foreach (KeyValuePair<string, IMcpTransport> entry in _transports)
            {
                McpTransportResult result = await entry.Value.ShutdownAsync(cancellationToken);
                if (!result.Success)
                {
                    _logger.LogWarning("MCP server {ServerId} failed to shut down cleanly: {Summary} - {Detail}", entry.Key, result.Summary, result.Detail);
                }
            }

            _transports.Clear();
            _serverTools.Clear();
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>Brings one MCP server up and registers its tools.</summary>
    /// <remarks>Called when the admin enables or registers a server. Creates the transport, runs initialize, creates an adapter per stored tool definition, and registers them in the tool registry.</remarks>
    /// <param name="serverId">The id of the MCP server to start.</param>
    /// <param name="cancellationToken">Cancels the startup.</param>
    public async Task<McpTransportResult> StartServerAsync(string serverId, CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            return await StartAndRegisterAsync(serverId, cancellationToken);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>Lists the ids of the servers whose transports are currently running.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<IReadOnlyList<string>> GetRunningServerIdsAsync(CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            return _transports.Keys.ToList();
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>Discovers the tools one MCP server reports.</summary>
    /// <remarks>Starts the server first when it is not running.</remarks>
    /// <param name="serverId">The id of the MCP server to query.</param>
    /// <param name="cancellationToken">Cancels the discovery.</param>
    public async Task<McpTransportResult<IReadOnlyList<McpDiscoveredTool>>> DiscoverToolsAsync(string serverId, CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            if (!_transports.ContainsKey(serverId))
            {
                McpTransportResult startResult = await StartAndRegisterAsync(serverId, cancellationToken);
                if (!startResult.Success)
                {
                    return McpTransportResult<IReadOnlyList<McpDiscoveredTool>>.Failed(startResult.Summary!, startResult.Detail!, startResult.ResolutionTip!);
                }
            }

            IMcpTransport transport = _transports[serverId];
            return await transport.ListToolsAsync(cancellationToken);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <inheritdoc />
    Task IHostedService.StartAsync(CancellationToken cancellationToken)
    {
        _authService.SignedIn += OnSignedIn;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    Task IHostedService.StopAsync(CancellationToken cancellationToken)
    {
        _authService.SignedIn -= OnSignedIn;
        return ShutdownAsync(cancellationToken);
    }

    private void OnSignedIn()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await InitializeAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "MCP server initialization failed after sign-in");
            }
        });
    }

    /// <summary>Shuts one MCP server down and unregisters its tools.</summary>
    /// <remarks>Called when the admin disables a server. Shuts down the transport and unregisters every tool the server owns from the tool registry.</remarks>
    /// <param name="serverId">The id of the MCP server to stop.</param>
    /// <param name="cancellationToken">Cancels the shutdown.</param>
    public async Task<McpTransportResult> StopServerAsync(string serverId, CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            if (!_transports.TryGetValue(serverId, out IMcpTransport? transport))
            {
                return McpTransportResult.Ok();
            }

            McpTransportResult shutdownResult = await transport.ShutdownAsync(cancellationToken);

            if (_serverTools.TryGetValue(serverId, out Dictionary<string, string>? tools))
            {
                foreach (string toolName in tools.Values)
                {
                    _toolRegistry.Unregister(toolName);
                }

                _serverTools.Remove(serverId);
            }

            _transports.Remove(serverId);
            _logger.LogInformation("MCP server {ServerId} stopped", serverId);
            return shutdownResult;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>Replaces one tool's adapter with an updated definition.</summary>
    /// <remarks>Called when the admin updates a tool's parameter mappings. The transport stays alive; only the adapter is swapped. The old adapter is unregistered from the tool registry and the new adapter is registered under the same tool name.</remarks>
    /// <param name="toolDefinitionId">The id of the tool definition that changed.</param>
    /// <param name="cancellationToken">Cancels the refresh.</param>
    public async Task<McpTransportResult> RefreshToolAsync(string toolDefinitionId, CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            McpToolDefinition? toolDefinition = await _toolStore.ReadAsync(toolDefinitionId, cancellationToken);
            if (toolDefinition is null)
            {
                return McpTransportResult.Failed(
                    "Tool not found",
                    $"No tool definition holds the id '{toolDefinitionId}'.",
                    "Check that the tool definition exists, then try again.");
            }

            string serverId = toolDefinition.McpServerId;
            if (!_transports.TryGetValue(serverId, out IMcpTransport? transport))
            {
                return McpTransportResult.Ok();
            }

            if (_serverTools.TryGetValue(serverId, out Dictionary<string, string>? tools) && tools.TryGetValue(toolDefinitionId, out string? oldToolName))
            {
                _toolRegistry.Unregister(oldToolName);
            }

            McpToolAdapter adapter = new(toolDefinition, transport);
            _toolRegistry.Register(adapter);
            if (!_serverTools.TryGetValue(serverId, out Dictionary<string, string>? serverToolMap))
            {
                serverToolMap = new Dictionary<string, string>();
                _serverTools[serverId] = serverToolMap;
            }

            serverToolMap[toolDefinitionId] = adapter.Descriptor.ToolName;
            _logger.LogInformation("MCP tool {ToolDefinitionId} refreshed", toolDefinitionId);
            return McpTransportResult.Ok();
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>Rewrites the stored category of the tools one server owns to the given value.</summary>
    /// <remarks>Called when the server's name changes. The tools' adapters are refreshed so the registry descriptors pick up the new category; a server that is not running refreshes on its next start instead.</remarks>
    /// <param name="serverId">The id of the server whose tools to update.</param>
    /// <param name="category">The category to stamp on the server's tools.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    public async Task UpdateToolCategoriesAsync(string serverId, string category, CancellationToken cancellationToken)
    {
        List<string> updatedIds = [];
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            IReadOnlyList<McpToolDefinition> storedTools = await _toolStore.ListAsync(null, cancellationToken);
            foreach (McpToolDefinition tool in storedTools.Where(t => t.McpServerId == serverId && t.Category != category))
            {
                await _toolStore.UpdateAsync(
                    new McpToolDefinition(tool.Id, tool.McpServerId, tool.McpToolName, tool.ToolName, tool.DisplayName, tool.Description, category, tool.Parameters),
                    cancellationToken);
                updatedIds.Add(tool.Id);
            }
        }
        finally
        {
            _semaphore.Release();
        }

        foreach (string toolId in updatedIds)
        {
            await RefreshToolAsync(toolId, cancellationToken);
        }
    }

    private IMcpTransport CreateTransport(McpServerDefinition definition) => definition.Transport switch
    {
        McpTransportType.Stdio => new StdioMcpTransport(definition.StartupConfig!, _settings, _loggerFactory.CreateLogger<StdioMcpTransport>(), _imageOptimizer),
        McpTransportType.Http => CreateHttpTransport(definition),
        _ => throw new InvalidOperationException($"Unsupported MCP transport type: {definition.Transport}"),
    };

    private HttpMcpTransport CreateHttpTransport(McpServerDefinition definition)
        => new(definition.ServerUrl!, definition.AuthConfig!, _secretService, _settings, _loggerFactory, _loggerFactory.CreateLogger<HttpMcpTransport>(), _imageOptimizer);

    private async Task<McpTransportResult> StartAndRegisterAsync(string serverId, CancellationToken cancellationToken)
    {
        if (_transports.ContainsKey(serverId))
        {
            return McpTransportResult.Failed(
                "Server already running",
                "A transport for this server is already active.",
                "Stop the server before starting it again.");
        }

        McpServerDefinition? definition = await _serverStore.ReadAsync(serverId, cancellationToken);
        if (definition is null)
        {
            return McpTransportResult.Failed(
                "Server not found",
                $"No MCP server definition holds the id '{serverId}'.",
                "Check that the server is registered, then try again.");
        }

        IMcpTransport transport = CreateTransport(definition);
        McpTransportResult initResult = await transport.InitializeAsync(cancellationToken);
        if (!initResult.Success)
        {
            return initResult;
        }

        IReadOnlyList<McpToolDefinition> storedTools = await _toolStore.ListAsync(null, cancellationToken);
        List<McpToolDefinition> serverTools = storedTools.Where(t => t.McpServerId == serverId).ToList();

        Dictionary<string, string> registered = new();
        try
        {
            foreach (McpToolDefinition toolDefinition in serverTools)
            {
                McpToolAdapter adapter = new(toolDefinition, transport);
                _toolRegistry.Register(adapter);
                registered[toolDefinition.Id] = adapter.Descriptor.ToolName;
            }
        }
        catch (Exception ex)
        {
            await transport.ShutdownAsync(cancellationToken);
            _logger.LogWarning(ex, "MCP server {ServerId} failed during tool registration; transport shut down", serverId);
            return McpTransportResult.Failed(
                "Tool registration failed",
                $"Registering the tools for server '{serverId}' failed: {ex.Message}",
                "Check the tool definitions for this server, then start it again.");
        }

        _transports[serverId] = transport;
        _serverTools[serverId] = registered;
        _logger.LogInformation("MCP server {ServerId} started with {ToolCount} tools", serverId, registered.Count);
        return McpTransportResult.Ok();
    }
}
