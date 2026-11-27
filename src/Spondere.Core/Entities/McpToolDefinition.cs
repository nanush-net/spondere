using Spondere.Core.Config;

namespace Spondere.Core.Entities;

/// <summary>An MCP tool registered with the client.</summary>
/// <remarks>
/// One definition per tool the owning MCP server reports. <see cref="McpToolName"/> is the name the server
/// reports; <see cref="ToolName"/> is the name Spondere registers and dispatches by.
/// </remarks>
public sealed record McpToolDefinition : ISpondereEntity
{
    /// <summary>The store-assigned entity id.</summary>
    public string Id { get; }

    /// <summary>The id of the MCP server that owns this tool.</summary>
    public string McpServerId { get; }

    /// <summary>The name the MCP server reports for the tool.</summary>
    public string McpToolName { get; }

    /// <summary>The name Spondere registers the tool under.</summary>
    public string ToolName { get; }

    /// <summary>The name the UI shows for the tool.</summary>
    public string DisplayName { get; }

    /// <summary>What the tool does.</summary>
    /// <value>Taken from discovery; editable.</value>
    public string Description { get; }

    /// <summary>The group the tool belongs to in the UI.</summary>
    public string Category { get; }

    /// <summary>The tool's parameters, one per parameter the MCP schema declares.</summary>
    public IReadOnlyList<McpToolParameter> Parameters { get; }

    /// <summary>Creates an MCP tool definition.</summary>
    /// <param name="id">Store-assigned entity id.</param>
    /// <param name="mcpServerId">The id of the MCP server that owns the tool.</param>
    /// <param name="mcpToolName">The name the MCP server reports for the tool.</param>
    /// <param name="toolName">The name Spondere registers the tool under.</param>
    /// <param name="displayName">The name the UI shows for the tool.</param>
    /// <param name="description">What the tool does.</param>
    /// <param name="category">The group the tool belongs to in the UI.</param>
    /// <param name="parameters">The tool's parameters, one per parameter the MCP schema declares.</param>
    public McpToolDefinition(
        string id,
        string mcpServerId,
        string mcpToolName,
        string toolName,
        string displayName,
        string description,
        string category,
        IReadOnlyList<McpToolParameter> parameters)
    {
        Id = id;
        McpServerId = mcpServerId;
        McpToolName = mcpToolName;
        ToolName = toolName;
        DisplayName = displayName;
        Description = description;
        Category = category;
        Parameters = parameters;
    }
}
