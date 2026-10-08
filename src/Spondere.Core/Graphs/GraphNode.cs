namespace Spondere.Core.Graphs;

public sealed record GraphNode
{
    public string NodeId { get; }

    public string NodeType { get; }

    public double X { get; }

    public double Y { get; }

    public NodeConfig? Config { get; }

    public GraphNode(string nodeId, string nodeType, double x, double y, NodeConfig? config = null)
    {
        NodeId = nodeId;
        NodeType = nodeType;
        X = x;
        Y = y;
        Config = config;
    }
}
