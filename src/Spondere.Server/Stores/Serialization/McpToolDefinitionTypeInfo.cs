using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Supplies the MCP tool definition store's entity-specific logic.</summary>
/// <remarks>The store's id is the tool definition's own id. The only filter predicate is the owning MCP server's id.</remarks>
internal sealed class McpToolDefinitionTypeInfo : EntityTypeInfo<McpToolDefinition>
{
    /// <summary>Reads the tool definition's id.</summary>
    /// <param name="entity">The tool definition to read.</param>
    /// <returns>The tool definition's id.</returns>
    public override string GetId(McpToolDefinition entity) => entity.Id;

    /// <summary>Reports whether a tool definition matches a filter.</summary>
    /// <remarks>An unrecognized predicate matches everything.</remarks>
    /// <param name="entity">The tool definition to test.</param>
    /// <param name="filter">The filter to match against.</param>
    /// <returns>True when the tool definition matches every predicate; false otherwise.</returns>
    public override bool MatchesFilter(McpToolDefinition entity, EntityStoreFilter filter)
    {
        foreach (KeyValuePair<string, string> predicate in filter.Predicates)
        {
            if (predicate.Key == "mcp_server_id" && entity.McpServerId != predicate.Value)
                return false;
        }

        return true;
    }
}
