using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Client.Config.Registries;
using Spondere.Core.Graphs;
using Spondere.Client.Engine.Registries;

namespace Spondere.Client.Engine.Validation;

/// <summary>Resolves the descriptors a check needs from the graph's ids and the registries.</summary>
/// <remarks>
/// Every check works from resolved descriptors rather than raw ids, so the lookups happen once per validation
/// pass and the checks themselves read only what they compare. An unresolved node type is a null descriptor:
/// the registration check reports it, and the checks that depend on a descriptor skip it.
/// </remarks>
internal static class NodeDescriptorResolver
{
    /// <summary>Resolves the descriptor of every node in the graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="nodeRegistry">The registry the node types resolve against.</param>
    /// <returns>The resolved descriptor per node id, null for a type that is not registered.</returns>
    internal static Dictionary<string, NodeDescriptor?> ResolveNodeDescriptors(IReadOnlyList<GraphNode> nodes, NodeRegistry nodeRegistry)
    {
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = [];
        foreach (GraphNode node in nodes)
            nodeDescriptorsByNodeId[node.NodeId] = ResolveNodeDescriptor(node, nodeRegistry);
        return nodeDescriptorsByNodeId;
    }

    /// <summary>Resolves one node's descriptor.</summary>
    /// <param name="node">The node to resolve.</param>
    /// <param name="nodeRegistry">The registry the node types resolve against.</param>
    /// <returns>The node type's descriptor, or null when the type is not registered.</returns>
    private static NodeDescriptor? ResolveNodeDescriptor(GraphNode node, NodeRegistry nodeRegistry)
    {
        if (!nodeRegistry.Has(node.NodeType))
            return null;

        return nodeRegistry.Resolve(node.NodeType).Descriptor;
    }

    /// <summary>Resolves the descriptors of an edge's endpoint nodes.</summary>
    /// <param name="edge">The edge to resolve.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <returns>The endpoint descriptors, null for an endpoint the graph does not carry.</returns>
    internal static (NodeDescriptor? Source, NodeDescriptor? Target) ResolveEdgeNodeDescriptors(
        GraphEdge edge,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        nodeDescriptorsByNodeId.TryGetValue(edge.SourceNodeId, out NodeDescriptor? source);
        nodeDescriptorsByNodeId.TryGetValue(edge.TargetNodeId, out NodeDescriptor? target);

        return (source, target);
    }

    /// <summary>Resolves whether an edge's endpoint nodes exist in the graph.</summary>
    /// <param name="edge">The edge to resolve.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <returns>Whether each endpoint node is present in the graph.</returns>
    internal static (bool SourceExists, bool TargetExists) ResolveEdgeEndpointExistence(
        GraphEdge edge,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        return (nodeDescriptorsByNodeId.ContainsKey(edge.SourceNodeId), nodeDescriptorsByNodeId.ContainsKey(edge.TargetNodeId));
    }

    /// <summary>Resolves the ports an edge wires.</summary>
    /// <param name="edge">The edge to resolve.</param>
    /// <param name="source">The source node's descriptor.</param>
    /// <param name="target">The target node's descriptor.</param>
    /// <returns>The resolved ports, null for a port the node does not declare under the wired name.</returns>
    internal static (PortDescriptor? Source, PortDescriptor? Target) ResolveEdgePortDescriptors(
        GraphEdge edge,
        NodeDescriptor source,
        NodeDescriptor target)
    {
        PortDescriptor? sourcePort = source.OutputPorts.FirstOrDefault(p => p.Name == edge.SourcePort);
        PortDescriptor? targetPort = target.InputPorts.FirstOrDefault(p => p.Name == edge.TargetPort);

        return (sourcePort, targetPort);
    }

    /// <summary>Resolves both endpoint ports of an edge.</summary>
    /// <param name="edge">The edge to resolve.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="sourcePort">The resolved source port, or null when the node declares no port under the wired name.</param>
    /// <param name="targetPort">The resolved target port, or null when the node declares no port under the wired name.</param>
    /// <returns>False when either endpoint node is absent from the graph, in which case the caller skips the edge; true otherwise.</returns>
    internal static bool TryResolveEdgePorts(
        GraphEdge edge,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        out PortDescriptor? sourcePort,
        out PortDescriptor? targetPort)
    {
        (bool sourceExists, bool targetExists) = ResolveEdgeEndpointExistence(edge, nodeDescriptorsByNodeId);
        if (!sourceExists || !targetExists)
        {
            sourcePort = null;
            targetPort = null;
            return false;
        }

        (NodeDescriptor? source, NodeDescriptor? target) = ResolveEdgeNodeDescriptors(edge, nodeDescriptorsByNodeId);
        (sourcePort, targetPort) = ResolveEdgePortDescriptors(edge, source!, target!);
        return true;
    }
}
