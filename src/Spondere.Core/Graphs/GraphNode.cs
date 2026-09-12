namespace Spondere.Core.Graphs;

public sealed record GraphNode
{
    public string NodeId { get; }

    public string NodeType { get; }

    public GraphNode(string nodeId, string nodeType)
    {
        NodeId = nodeId;
        NodeType = nodeType;
    }
}