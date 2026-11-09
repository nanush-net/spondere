using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Client.Config.Registries;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Decides which nodes the runtime seeds, and checks that a seeded source never shares an input port.</summary>
/// <remarks>
/// A seeded source is a node the runtime starts at run start without waiting for an edge. Its delivery is sticky,
/// so the value it emits stays readable for every pass of a loop. Everything validation knows about seeded
/// sources lives here, because two checks need the same answer and a second copy would drift.
/// The eligibility rule mirrors the runtime's, read from graph data alone: the node takes no incoming edge, is not
/// a trigger, and every required input port carries a value without an edge. A node that fails the last clause is
/// not seeded, so nothing starts it, and the issue text for a loop that depends on it points at that port.
/// </remarks>
internal static class SeedEligibility
{
    /// <summary>Reports whether the runtime seeds a node.</summary>
    /// <param name="node">The node to test.</param>
    /// <param name="edgesByTarget">The graph's edges indexed by target node id.</param>
    /// <param name="descriptor">The node's descriptor, or null when its type is not registered.</param>
    /// <param name="nodeLookup">The lookup the node type's declared defaults resolve against.</param>
    /// <returns>True when the runtime starts the node without an edge; false otherwise.</returns>
    internal static bool IsSeedEligible(
        GraphNode node,
        Dictionary<string, List<GraphEdge>> edgesByTarget,
        NodeDescriptor? descriptor,
        NodeRegistry nodeLookup)
    {
        if (descriptor is null)
            return false;

        if (descriptor.IsTrigger)
            return false;

        if (edgesByTarget.ContainsKey(node.NodeId))
            return false;

        return FindUnsatisfiedRequiredPort(node, descriptor, nodeLookup) is null;
    }

    /// <summary>Finds the first required input port the node cannot satisfy without an edge.</summary>
    /// <remarks>
    /// A port is satisfiable without an edge when the node declares a default for it or the graph pins a value on
    /// it. A projection control that claims the node does not count: the runtime's seeding reads values, and a
    /// claimed input resolves to no value.
    /// </remarks>
    /// <param name="node">The node whose ports to read.</param>
    /// <param name="descriptor">The node's descriptor.</param>
    /// <param name="nodeLookup">The lookup the node type's declared defaults resolve against.</param>
    /// <returns>The first unsatisfiable required port, or null when every required port carries a value.</returns>
    internal static PortDescriptor? FindUnsatisfiedRequiredPort(
        GraphNode node,
        NodeDescriptor descriptor,
        NodeRegistry nodeLookup)
    {
        NodeDefaults? defaults = nodeLookup.ResolveDefaults(node.NodeType);

        foreach (PortDescriptor port in descriptor.InputPorts)
        {
            if (!port.Required)
                continue;

            bool hasDefault = defaults is not null && defaults.Values.ContainsKey(port.Name);
            bool isPinned = node.Config is not null && node.Config.Values.ContainsKey(port.Name);

            if (!hasDefault && !isPinned)
                return port;
        }

        return null;
    }
}

/// <summary>Checks that a seeded source never shares an input port with another source.</summary>
/// <remarks>
/// A delivery from a seeded source marks the port's buffer sticky, and a sticky buffer keeps its payloads instead
/// of clearing them when the node consumes the port. A port carrying both a seeded source and any other source
/// therefore accumulates every delivery for the whole run, and the node reads the first payload it ever received
/// rather than the pass's own value.
/// This is a structural defect, not a loop defect: it holds on any graph, in or out of a loop, so the check runs
/// with the structural checks rather than with the loop checks.
/// </remarks>
internal static class SeedSourceChecks
{
    /// <summary>Checks every input port for a seeded source sharing it with another source.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="nodeLookup">The lookup the node type's declared defaults resolve against.</param>
    /// <returns>One issue per shared port, or an empty list when no seeded source shares a port.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckSeededSourcePortSharing(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        NodeRegistry nodeLookup)
    {
        Dictionary<string, List<GraphEdge>> edgesByTarget = IndexEdgesByTarget(edges);
        Dictionary<string, string> labelsByNodeId = NodeLabel.Build(nodes);
        Dictionary<string, GraphNode> nodesById = nodes.ToDictionary(node => node.NodeId);

        List<ValidationIssue> issues = [];

        foreach (GraphNode node in nodes)
        {
            if (nodeDescriptorsByNodeId.GetValueOrDefault(node.NodeId) is not { } descriptor)
                continue;

            foreach (PortDescriptor port in descriptor.InputPorts)
            {
                List<GraphEdge> seededEdges = [];
                List<GraphEdge> otherEdges = [];

                foreach (GraphEdge edge in EdgesInto(edgesByTarget, node.NodeId))
                {
                    if (edge.TargetPort != port.Name)
                        continue;

                    if (!nodesById.TryGetValue(edge.SourceNodeId, out GraphNode? sourceNode))
                        continue;

                    bool isSeeded = SeedEligibility.IsSeedEligible(
                        sourceNode,
                        edgesByTarget,
                        nodeDescriptorsByNodeId.GetValueOrDefault(edge.SourceNodeId),
                        nodeLookup);

                    if (isSeeded)
                        seededEdges.Add(edge);
                    else
                        otherEdges.Add(edge);
                }

                if (seededEdges.Count == 0 || otherEdges.Count == 0)
                    continue;

                issues.Add(new ValidationIssue(
                    "seeded-source-port-sharing",
                    EdgeKey.Of(otherEdges[0]),
                    $"node '{NodeLabel.Of(node)}' has input port '{port.Name}' fed by the seeded source '{NodeLabel.For(seededEdges[0].SourceNodeId, labelsByNodeId)}' and also by {JoinLabels(otherEdges, labelsByNodeId)}, so the port keeps every delivery for the whole run and the node reads the first value it ever received instead of the current one",
                    "Give the seeded source its own input port, or remove the seeded source from this port."));
            }
        }

        return issues;
    }

    /// <summary>Indexes the graph's edges by target node id.</summary>
    /// <param name="edges">The graph's edges.</param>
    /// <returns>The edges per target node id. Empty when the graph has no edges.</returns>
    internal static Dictionary<string, List<GraphEdge>> IndexEdgesByTarget(IReadOnlyList<GraphEdge> edges)
    {
        Dictionary<string, List<GraphEdge>> edgesByTarget = [];

        foreach (GraphEdge edge in edges)
        {
            if (!edgesByTarget.TryGetValue(edge.TargetNodeId, out List<GraphEdge>? targetEdges))
                edgesByTarget[edge.TargetNodeId] = targetEdges = [];
            targetEdges.Add(edge);
        }

        return edgesByTarget;
    }

    /// <summary>Reads the edges arriving at one node.</summary>
    /// <param name="edgesByTarget">The graph's edges indexed by target node id.</param>
    /// <param name="nodeId">Id of the node to read.</param>
    /// <returns>The edges arriving at the node. Empty when none do.</returns>
    internal static IReadOnlyList<GraphEdge> EdgesInto(
        Dictionary<string, List<GraphEdge>> edgesByTarget,
        string nodeId) =>
        edgesByTarget.TryGetValue(nodeId, out List<GraphEdge>? edges) ? edges : [];

    /// <summary>Joins the labels of a set of edges' source nodes.</summary>
    /// <param name="edges">The edges to name.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>The quoted labels, comma separated. Never null.</returns>
    private static string JoinLabels(IReadOnlyList<GraphEdge> edges, IReadOnlyDictionary<string, string> labelsByNodeId) =>
        string.Join(", ", edges.Select(edge => $"'{NodeLabel.For(edge.SourceNodeId, labelsByNodeId)}'"));
}
