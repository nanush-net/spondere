using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Supplies the MCP server definition store's entity-specific logic.</summary>
/// <remarks>The store's id is the server definition's own id. The filter predicates are the transport and the enabled flag.</remarks>
internal sealed class McpServerDefinitionTypeInfo : EntityTypeInfo<McpServerDefinition>
{
    /// <summary>Reads the server definition's id.</summary>
    /// <param name="entity">The server definition to read.</param>
    /// <returns>The server definition's id.</returns>
    public override string GetId(McpServerDefinition entity) => entity.Id;

    /// <summary>Reports whether a server definition matches a filter.</summary>
    /// <remarks>An unrecognized predicate matches everything.</remarks>
    /// <param name="entity">The server definition to test.</param>
    /// <param name="filter">The filter to match against.</param>
    /// <returns>True when the server definition matches every predicate; false otherwise.</returns>
    public override bool MatchesFilter(McpServerDefinition entity, EntityStoreFilter filter)
    {
        foreach (KeyValuePair<string, string> predicate in filter.Predicates)
        {
            if (predicate.Key == "transport" && !string.Equals(entity.Transport.ToString(), predicate.Value, StringComparison.OrdinalIgnoreCase))
                return false;

            if (predicate.Key == "enabled" && !string.Equals(entity.Enabled.ToString().ToLowerInvariant(), predicate.Value, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }
}
