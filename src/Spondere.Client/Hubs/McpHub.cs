using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Mcp;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for MCP server definitions and their tools.</summary>
[Authorize]
public sealed class McpHub : Hub
{
    private readonly IEntityStore<McpServerDefinition> _serverStore;
    private readonly IEntityStore<McpToolDefinition> _toolStore;
    private readonly McpClientManager _mcpClientManager;

    /// <summary>Creates the hub.</summary>
    /// <param name="serverStore">The store holding the MCP server definitions.</param>
    /// <param name="toolStore">The store holding the MCP tool definitions.</param>
    /// <param name="mcpClientManager">The manager that owns MCP transport lifecycle and tool registration.</param>
    public McpHub(
        IEntityStore<McpServerDefinition> serverStore,
        IEntityStore<McpToolDefinition> toolStore,
        McpClientManager mcpClientManager)
    {
        _serverStore = serverStore;
        _toolStore = toolStore;
        _mcpClientManager = mcpClientManager;
    }

    /// <summary>Lists the configured MCP servers.</summary>
    public Task<IReadOnlyList<McpServerDefinition>> ListMcpServers()
        => _serverStore.ListAsync(null, Context.ConnectionAborted).AsTask();

    /// <summary>Gets an MCP server definition.</summary>
    public Task<McpServerDefinition?> GetMcpServer(string id)
        => _serverStore.ReadAsync(id, Context.ConnectionAborted).AsTask();

    /// <summary>Creates an MCP server definition.</summary>
    public Task<McpServerDefinition> CreateMcpServer(McpServerDefinition server)
        => _serverStore.CreateAsync(server, Context.ConnectionAborted).AsTask();

    /// <summary>Updates an MCP server definition.</summary>
    public Task<McpServerDefinition> UpdateMcpServer(McpServerDefinition server)
        => _serverStore.UpdateAsync(server, Context.ConnectionAborted).AsTask();

    /// <summary>Deletes an MCP server definition.</summary>
    public Task<bool> DeleteMcpServer(string id)
        => _serverStore.DeleteAsync(id, Context.ConnectionAborted).AsTask();

    /// <summary>Starts an MCP server and registers its tools.</summary>
    /// <param name="serverId">The id of the MCP server to start.</param>
    public Task StartMcpServer(string serverId)
        => _mcpClientManager.StartServerAsync(serverId, Context.ConnectionAborted);

    /// <summary>Stops an MCP server and unregisters its tools.</summary>
    /// <param name="serverId">The id of the MCP server to stop.</param>
    public Task StopMcpServer(string serverId)
        => _mcpClientManager.StopServerAsync(serverId, Context.ConnectionAborted);

    /// <summary>Gets an MCP tool definition.</summary>
    public Task<McpToolDefinition?> GetMcpTool(string id)
        => _toolStore.ReadAsync(id, Context.ConnectionAborted).AsTask();

    /// <summary>Creates an MCP tool definition with parameter mappings.</summary>
    public Task<McpToolDefinition> CreateMcpTool(McpToolDefinition tool)
        => _toolStore.CreateAsync(tool, Context.ConnectionAborted).AsTask();

    /// <summary>Updates an MCP tool definition's parameter mappings.</summary>
    /// <remarks>If the owning MCP server is running, the tool's adapter is refreshed so the gate sees the updated mappings immediately.</remarks>
    public async Task<McpToolDefinition> UpdateMcpTool(McpToolDefinition tool)
    {
        McpToolDefinition updated = await _toolStore.UpdateAsync(tool, Context.ConnectionAborted);
        await _mcpClientManager.RefreshToolAsync(tool.Id, Context.ConnectionAborted);
        return updated;
    }

    /// <summary>Deletes an MCP tool definition.</summary>
    public Task<bool> DeleteMcpTool(string id)
        => _toolStore.DeleteAsync(id, Context.ConnectionAborted).AsTask();

    /// <summary>Lists the discovered MCP tools.</summary>
    /// <param name="serverId">The id of the MCP server whose tools to list, or null to list every tool.</param>
    public Task<IReadOnlyList<McpToolDefinition>> ListMcpTools(string? serverId)
    {
        EntityStoreFilter? filter = serverId is null
            ? null
            : new EntityStoreFilter(new Dictionary<string, string> { ["mcp_server_id"] = serverId });
        return _toolStore.ListAsync(filter, Context.ConnectionAborted).AsTask();
    }
}
