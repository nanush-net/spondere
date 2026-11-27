using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Mcp;
using Spondere.Client.Registries;
using Spondere.Client.Services;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Mcp;

/// <summary>Brings the configured MCP servers up and registers their tools with the tool registry.</summary>
public sealed class McpClientManager
{
    private readonly IEntityStore<McpServerDefinition> _serverStore;
    private readonly IEntityStore<McpToolDefinition> _toolStore;
    private readonly ToolRegistry _toolRegistry;
    private readonly SecretService _secretService;
    private readonly IEnumerable<IMcpCredentialParser> _credentialParsers;
    private readonly ILogger<McpClientManager> _logger;

    /// <summary>Creates the manager.</summary>
    /// <param name="serverStore">The store holding the configured MCP servers.</param>
    /// <param name="toolStore">The store holding the discovered MCP tool definitions.</param>
    /// <param name="toolRegistry">The registry the discovered tools are registered in.</param>
    /// <param name="secretService">The credential service the raw credential JSON is read from.</param>
    /// <param name="credentialParsers">The credential parsers available, keyed by parser id.</param>
    /// <param name="logger">The logger for the manager.</param>
    public McpClientManager(
        IEntityStore<McpServerDefinition> serverStore,
        IEntityStore<McpToolDefinition> toolStore,
        ToolRegistry toolRegistry,
        SecretService secretService,
        IEnumerable<IMcpCredentialParser> credentialParsers,
        ILogger<McpClientManager> logger)
    {
        _serverStore = serverStore;
        _toolStore = toolStore;
        _toolRegistry = toolRegistry;
        _secretService = secretService;
        _credentialParsers = credentialParsers;
        _logger = logger;
    }

    /// <summary>Brings the enabled MCP servers up and registers their tools.</summary>
    /// <remarks>
    /// Fetches the server definitions, filters to the enabled ones, creates a transport per server, runs
    /// initialize and tool discovery on each, creates an adapter per discovered tool, and registers the
    /// adapters in the tool registry.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the startup.</param>
    public Task InitializeAsync(CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }

    /// <summary>Shuts the MCP servers down.</summary>
    /// <param name="cancellationToken">Cancels the shutdown.</param>
    public Task ShutdownAsync(CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }

    /// <summary>Brings one MCP server up and registers its tools.</summary>
    /// <remarks>Called when the admin enables or registers a server. Creates the transport, runs initialize and tool discovery, creates an adapter per tool, and registers them in the tool registry.</remarks>
    /// <param name="serverId">The id of the MCP server to start.</param>
    /// <param name="cancellationToken">Cancels the startup.</param>
    public Task StartServerAsync(string serverId, CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }

    /// <summary>Shuts one MCP server down and unregisters its tools.</summary>
    /// <remarks>Called when the admin disables a server. Shuts down the transport and unregisters every tool the server owns from the tool registry.</remarks>
    /// <param name="serverId">The id of the MCP server to stop.</param>
    /// <param name="cancellationToken">Cancels the shutdown.</param>
    public Task StopServerAsync(string serverId, CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }

    /// <summary>Replaces one tool's adapter with an updated definition.</summary>
    /// <remarks>Called when the admin updates a tool's parameter mappings. The transport stays alive; only the adapter is swapped. The old adapter is unregistered from the tool registry and the new adapter is registered under the same tool name.</remarks>
    /// <param name="toolDefinitionId">The id of the tool definition that changed.</param>
    /// <param name="cancellationToken">Cancels the refresh.</param>
    public Task RefreshToolAsync(string toolDefinitionId, CancellationToken cancellationToken)
    {
        // placeholder
        throw new NotImplementedException();
    }
}
