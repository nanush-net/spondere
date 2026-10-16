namespace Spondere.Core.Graphs;

/// <summary>One node placed in a graph.</summary>
public sealed record GraphNode
{
    /// <summary>The node's id within the graph.</summary>
    public string NodeId { get; }

    /// <summary>The node's type name.</summary>
    public string NodeType { get; }

    /// <summary>The node's display name.</summary>
    /// <value>Null means the node type is used as the label. Authoring state, not config; it travels with the archetype.</value>
    public string? DisplayName { get; }

    /// <summary>The node's horizontal position on the canvas.</summary>
    public double X { get; }

    /// <summary>The node's vertical position on the canvas.</summary>
    public double Y { get; }

    /// <summary>The graph author's config choices for the node.</summary>
    /// <value>Null when the author made no config choice.</value>
    public NodeConfig? Config { get; }

    /// <summary>Creates a graph node.</summary>
    /// <param name="nodeId">Node id within the graph.</param>
    /// <param name="nodeType">Node type name.</param>
    /// <param name="x">Horizontal position on the canvas.</param>
    /// <param name="y">Vertical position on the canvas.</param>
    /// <param name="config">Graph author's config choices, or null.</param>
    /// <param name="displayName">Node display name, or null to use the node type as the label.</param>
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
