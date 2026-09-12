namespace Spondere.Core.Graphs;

public sealed record GraphEdge
{
    public string SourceNodeId { get; }

    public string SourcePort { get; }

    public string TargetNodeId { get; }

    public string TargetPort { get; }

    public GraphEdge(string sourceNodeId, string sourcePort, string targetNodeId, string targetPort)
    {
        SourceNodeId = sourceNodeId;
        SourcePort = sourcePort;
        TargetNodeId = targetNodeId;
        TargetPort = targetPort;
    }
}