namespace Spondere.Core.Graphs;

public sealed record ValidatedGraph
{
    public IReadOnlyList<GraphNode> Nodes { get; }

    public IReadOnlyList<GraphEdge> Edges { get; }

    public string GraphHash { get; }

    public ValidatedGraph(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, string graphHash)
    {
        Nodes = nodes;
        Edges = edges;
        GraphHash = graphHash;
    }
}
