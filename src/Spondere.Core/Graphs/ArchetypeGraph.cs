namespace Spondere.Core.Graphs;

// Pure graph data: nodes, edges, hash. What the store persists. What
// ConfigSurfaceExtractor reads. No validation claim - the hash is a
// fingerprint, not a guarantee. (D-GE-059)
public sealed record ArchetypeGraph
{
    public IReadOnlyList<GraphNode> Nodes { get; }

    public IReadOnlyList<GraphEdge> Edges { get; }

    public string GraphHash { get; }

    public ArchetypeGraph(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, string graphHash)
    {
        Nodes = nodes;
        Edges = edges;
        GraphHash = graphHash;
    }
}