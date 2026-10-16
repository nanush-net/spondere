namespace Spondere.Core.Graphs;

/// <summary>The graph data the store persists: nodes, edges, and a hash.</summary>
/// <remarks>
/// Pure data. The graph hash is a fingerprint of the graph, not a validation claim.
/// </remarks>
public sealed record ArchetypeGraph
{
    /// <summary>The graph's nodes.</summary>
    public IReadOnlyList<GraphNode> Nodes { get; }

    /// <summary>The graph's edges.</summary>
    public IReadOnlyList<GraphEdge> Edges { get; }

    /// <summary>The graph's fingerprint.</summary>
    public string GraphHash { get; }

    /// <summary>Creates a graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="graphHash">The graph's fingerprint.</param>
    public ArchetypeGraph(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, string graphHash)
    {
        Nodes = nodes;
        Edges = edges;
        GraphHash = graphHash;
    }
}
