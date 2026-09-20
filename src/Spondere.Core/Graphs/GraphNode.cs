namespace Spondere.Core.Graphs;

public sealed record GraphNode
{
    public string NodeId { get; }

    public string NodeType { get; }

    public NodeConfig? Config { get; }

    public GraphNode(string nodeId, string nodeType, NodeConfig? config = null)
    {
        NodeId = nodeId;
        NodeType = nodeType;
        Config = config;
    }
}