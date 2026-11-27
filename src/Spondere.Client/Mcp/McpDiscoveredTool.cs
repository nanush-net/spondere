using System.Text.Json;

namespace Spondere.Client.Mcp;

/// <summary>A tool as reported by an MCP server during discovery.</summary>
internal sealed record McpDiscoveredTool
{
    /// <summary>The name the server reports for the tool.</summary>
    public string Name { get; }

    /// <summary>What the tool does, as the server reports it.</summary>
    public string Description { get; }

    /// <summary>The raw JSON Schema for the tool's parameters.</summary>
    public JsonElement InputSchema { get; }

    /// <summary>Creates a discovered tool.</summary>
    /// <param name="name">The name the server reports for the tool.</param>
    /// <param name="description">What the tool does, as the server reports it.</param>
    /// <param name="inputSchema">The raw JSON Schema for the tool's parameters.</param>
    public McpDiscoveredTool(string name, string description, JsonElement inputSchema)
    {
        Name = name;
        Description = description;
        InputSchema = inputSchema;
    }
}
