namespace Spondere.Core.Graphs;

public sealed record GraphNode
{
    public string NodeId { get; }

    public string NodeType { get; }

    // Per-instance graph authoring state, same category as X/Y. Null means
    // "use NodeType as label." Travels with the archetype; not config.
    public string? DisplayName { get; }

    public double X { get; }

    public double Y { get; }

    public NodeConfig? Config { get; }

    public GraphNode(
        string nodeId,
        string nodeType,
        double x,
        double y,
        NodeConfig? config = null,
        string? displayName = null)
    {
        NodeId = nodeId;
        NodeType = nodeType;
        X = x;
        Y = y;
        Config = config;
        DisplayName = displayName;
    }
}
