namespace Spondere.Core.Graphs;

/// <summary>A connection from one node's output port to another node's input port.</summary>
public sealed record GraphEdge
{
    /// <summary>The id of the node the edge starts at.</summary>
    public string SourceNodeId { get; }

    /// <summary>The name of the source node's output port.</summary>
    public string SourcePort { get; }

    /// <summary>The id of the node the edge ends at.</summary>
    public string TargetNodeId { get; }

    /// <summary>The name of the target node's input port.</summary>
    public string TargetPort { get; }

    ///<summary>The order the input buffer will deliver the edges connected to an input port with an AND convergence condition</summary>
    public int? Order { get; }

    /// <summary>The points the edge is routed through on the canvas, in order.</summary>
    /// <value>Empty when the edge is drawn straight from its ports.</value>
    /// <remarks>Presentation only, like a node's position: no check reads it and the graph hash leaves it out.</remarks>
    public IReadOnlyList<EdgeWaypoint> Waypoints { get; }

    /// <summary>Creates an edge.</summary>
    /// <param name="sourceNodeId">Id of the node the edge starts at.</param>
    /// <param name="sourcePort">Name of the source node's output port.</param>
    /// <param name="targetNodeId">Id of the node the edge ends at.</param>
    /// <param name="targetPort">Name of the target node's input port.</param>
    /// <param name="order">The order the input buffer will deliver the edges connected to an input port with an AND convergence condition</param>
    /// <param name="waypoints">Points the edge is routed through, or null when it is drawn straight.</param>
    public GraphEdge(
        string sourceNodeId,
        string sourcePort,
        string targetNodeId,
        string targetPort,
        int? order,
        IReadOnlyList<EdgeWaypoint>? waypoints = null)
    {
        SourceNodeId = sourceNodeId;
        SourcePort = sourcePort;
        TargetNodeId = targetNodeId;
        TargetPort = targetPort;
        Order = order;
        Waypoints = waypoints ?? [];
    }
}
