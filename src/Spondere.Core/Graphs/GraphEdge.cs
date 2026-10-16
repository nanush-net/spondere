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

    /// <summary>Creates an edge.</summary>
    /// <param name="sourceNodeId">Id of the node the edge starts at.</param>
    /// <param name="sourcePort">Name of the source node's output port.</param>
    /// <param name="targetNodeId">Id of the node the edge ends at.</param>
    /// <param name="targetPort">Name of the target node's input port.</param>
    public GraphEdge(string sourceNodeId, string sourcePort, string targetNodeId, string targetPort)
    {
        SourceNodeId = sourceNodeId;
        SourcePort = sourcePort;
        TargetNodeId = targetNodeId;
        TargetPort = targetPort;
    }
}
