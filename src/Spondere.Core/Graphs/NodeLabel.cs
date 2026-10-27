namespace Spondere.Core.Graphs;

/// <summary>Names a node the way the author sees it on the canvas.</summary>
/// <remarks>
/// An issue names a node by its display name and the last four characters of its id, never by the id alone: the
/// author works from the canvas, where the node carries a name, and a bare identifier tells them nothing.
/// The display name falls back to the node type, because a node the author never renamed carries no display name.
/// The short id follows in parentheses, so two nodes sharing a type stay distinguishable.
/// One statement of that form, because every surface that names a node has to agree with the others.
/// </remarks>
public static class NodeLabel
{
    /// <summary>Names a node the graph carries.</summary>
    /// <param name="node">The node to name.</param>
    /// <returns>The node's display name and short id. Never null.</returns>
    public static string Of(GraphNode node) =>
        $"{node.DisplayName ?? node.NodeType} ({ShortId(node.NodeId)})";

    /// <summary>Names a node from its id, using labels resolved from the graph.</summary>
    /// <remarks>A node the graph does not carry has no label to resolve, so the short id stands alone.</remarks>
    /// <param name="nodeId">Id of the node to name.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>The node's label, or its short id when the graph does not carry the node. Never null.</returns>
    public static string For(string nodeId, IReadOnlyDictionary<string, string> labelsByNodeId) =>
        labelsByNodeId.TryGetValue(nodeId, out string? label) ? label : ShortId(nodeId);

    /// <summary>Builds the display label of every node in the graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <returns>The display label per node id. Empty when the graph carries no nodes.</returns>
    public static Dictionary<string, string> Build(IReadOnlyList<GraphNode> nodes)
    {
        Dictionary<string, string> labelsByNodeId = [];
        foreach (GraphNode node in nodes)
            labelsByNodeId[node.NodeId] = Of(node);

        return labelsByNodeId;
    }

    /// <summary>Takes the last four characters of a node id.</summary>
    /// <param name="nodeId">The node id to shorten.</param>
    /// <returns>The last four characters, or the whole id when it is shorter. Never null.</returns>
    private static string ShortId(string nodeId) =>
        nodeId.Length <= 4 ? nodeId : nodeId[^4..];
}
