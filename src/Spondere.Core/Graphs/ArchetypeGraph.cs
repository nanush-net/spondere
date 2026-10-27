namespace Spondere.Core.Graphs;

/// <summary>The graph data the store persists: nodes, edges, variables, and a hash.</summary>
/// <remarks>
/// Pure data. The graph hash is a fingerprint of the graph, not a validation claim.
/// </remarks>
public sealed record ArchetypeGraph
{
    /// <summary>The graph's nodes.</summary>
    public IReadOnlyList<GraphNode> Nodes { get; }

    /// <summary>The graph's edges.</summary>
    public IReadOnlyList<GraphEdge> Edges { get; }

    /// <summary>The variables the graph declares.</summary>
    /// <value>Empty when the graph declares none. Never null.</value>
    /// <remarks>
    /// A variable node references a declaration by id, so the declarations are graph data rather than node
    /// config: one name, one owner, and a rename that every reference follows.
    /// </remarks>
    public IReadOnlyList<VariableDeclaration> Variables { get; }

    /// <summary>The graph's fingerprint.</summary>
    public string GraphHash { get; }

    /// <summary>Creates a graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="graphHash">The graph's fingerprint.</param>
    /// <param name="variables">The variables the graph declares, or null when it declares none.</param>
    public ArchetypeGraph(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        string graphHash,
        IReadOnlyList<VariableDeclaration>? variables = null)
    {
        Nodes = nodes;
        Edges = edges;
        GraphHash = graphHash;
        Variables = variables ?? [];
    }
}
