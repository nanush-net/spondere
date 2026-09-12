using Spondere.Core.Graphs;

namespace Spondere.Engine.Validation;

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