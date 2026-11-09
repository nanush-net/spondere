using Spondere.Abstractions.Ports;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Checks that an edge connects two nodes that exist and two ports that fit each other.</summary>
/// <remarks>
/// The checks are ordered from the edge's endpoints inward: the endpoint nodes, then the ports those nodes
/// declare, then the types the ports carry. A check assumes the one before it held, so a defect is reported
/// once, at the level where the author can act on it.
/// </remarks>
internal static class EdgeChecks
{
    /// <summary>Checks that an edge's endpoint nodes exist in the graph.</summary>
    /// <remarks>A missing endpoint has no node to name, so the issue names it by its short id alone.</remarks>
    /// <param name="edge">The edge to check.</param>
    /// <param name="sourceExists">Whether the source node exists.</param>
    /// <param name="targetExists">Whether the target node exists.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>An issue naming every missing endpoint, or null when both endpoints exist.</returns>
    internal static ValidationIssue? CheckEdgeNodeIds(
        GraphEdge edge,
        bool sourceExists,
        bool targetExists,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        if (sourceExists && targetExists)
            return null;

        string missing = !sourceExists && !targetExists
            ? $"'{NodeLabel.For(edge.SourceNodeId, labelsByNodeId)}', '{NodeLabel.For(edge.TargetNodeId, labelsByNodeId)}'"
            : !sourceExists
                ? $"'{NodeLabel.For(edge.SourceNodeId, labelsByNodeId)}'"
                : $"'{NodeLabel.For(edge.TargetNodeId, labelsByNodeId)}'";

        return new ValidationIssue(
            "edge-node-exists",
            EdgeKey.Of(edge),
            $"edge references node {missing} which does not exist in the graph",
            "Remove the edge or restore the node.");
    }

    /// <summary>Checks that an edge's endpoint nodes declare the wired ports.</summary>
    /// <param name="edge">The edge to check.</param>
    /// <param name="sourcePort">The resolved source port, or null when the node declares no port under the wired name.</param>
    /// <param name="targetPort">The resolved target port, or null when the node declares no port under the wired name.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>An issue naming every missing port, or null when both ports exist.</returns>
    internal static ValidationIssue? CheckEdgePortNames(
        GraphEdge edge,
        PortDescriptor? sourcePort,
        PortDescriptor? targetPort,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        if (sourcePort is not null && targetPort is not null)
            return null;

        string missing = sourcePort is null && targetPort is null
            ? $"on '{NodeLabel.For(edge.SourceNodeId, labelsByNodeId)}': '{edge.SourcePort}', on '{NodeLabel.For(edge.TargetNodeId, labelsByNodeId)}': '{edge.TargetPort}'"
            : sourcePort is null
                ? $"on '{NodeLabel.For(edge.SourceNodeId, labelsByNodeId)}': '{edge.SourcePort}'"
                : $"on '{NodeLabel.For(edge.TargetNodeId, labelsByNodeId)}': '{edge.TargetPort}'";

        return new ValidationIssue(
            "edge-port-exists",
            EdgeKey.Of(edge),
            $"edge references port {missing} which does not exist on the node",
            "Rewire the edge to an existing port or remove the edge.");
    }

    /// <summary>Checks that the two ports an edge connects carry matching types.</summary>
    /// <remarks>An input activation port accepts any type. Types match when the target port carries the activation signal, or when the two type names are equal.</remarks>
    /// <param name="edge">The edge to check.</param>
    /// <param name="sourcePort">The resolved source port.</param>
    /// <param name="targetPort">The resolved target port.</param>
    /// <returns>An issue naming the mismatched types, or null when the types match.</returns>
    internal static ValidationIssue? CheckEdgeTypeMatch(GraphEdge edge, PortDescriptor sourcePort, PortDescriptor targetPort)
    {
        return targetPort.TypeName == typeof(Abstractions.Types.Resources.ActivationSignal).Name
            || sourcePort.TypeName == targetPort.TypeName ? null
            : new ValidationIssue(
                "edge-type-match",
                EdgeKey.Of(edge),
                $"port type mismatch: '{sourcePort.TypeName}' cannot feed '{targetPort.TypeName}'",
                "Wire ports carrying the same type name.");
    }
}
