using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Builds the key that identifies an edge.</summary>
/// <remarks>
/// One edge has one key wherever it is named: a validation issue anchors on it, and the browser matches it
/// against the edge it renders. The browser derives the same string from the same four fields, so the shape is
/// a contract between the two sides rather than a display choice.
/// </remarks>
internal static class EdgeKey
{
    /// <summary>Builds an edge's key.</summary>
    /// <param name="edge">The edge to key.</param>
    /// <returns>The source node and port joined to the target node and port by an arrow. Never null.</returns>
    internal static string Of(GraphEdge edge) =>
        $"{edge.SourceNodeId}.{edge.SourcePort}->{edge.TargetNodeId}.{edge.TargetPort}";
}
