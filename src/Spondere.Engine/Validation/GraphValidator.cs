using System.Security.Cryptography;
using System.Text.Json;
using Spondere.Abstractions.Ports;
using Spondere.Core.Graphs;
using Spondere.Engine.Registries;

namespace Spondere.Engine.Validation;

internal static class GraphValidator
{
    public static ValidationOutcome Validate(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, NodeRegistry nodeRegistry)
    {
        List<ValidationIssue> issues = [];
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = [];

        foreach (GraphNode node in nodes)
        {
            nodeDescriptorsByNodeId[node.NodeId] = ResolveNodeDescriptor(node, nodeRegistry);

            ValidationIssue? issue = CheckNodeTypeRegistered(node, nodeDescriptorsByNodeId[node.NodeId]);
            if (issue is not null)
                issues.Add(issue);
        }

        foreach (GraphEdge edge in edges)
        {
            (bool sourceExists, bool targetExists) = ResolveEdgeEndpointExistence(edge, nodeDescriptorsByNodeId);

            ValidationIssue? endpointsIssue = CheckEdgeNodeIds(edge, sourceExists, targetExists);
            if (endpointsIssue is not null)
            {
                issues.Add(endpointsIssue);
                continue;
            }

            (NodeDescriptor? source, NodeDescriptor? target) = ResolveEdgeNodeDescriptors(edge, nodeDescriptorsByNodeId);

            (PortDescriptor? sourcePort, PortDescriptor? targetPort) = ResolveEdgePortDescriptors(edge, source!, target!);
            if (sourcePort is null || targetPort is null)
            {
                issues.Add(CheckEdgePortNames(edge, sourcePort, targetPort)!);
                continue;
            }

            ValidationIssue? issue = CheckEdgeTypeMatch(edge, sourcePort, targetPort);
            if (issue is not null)
                issues.Add(issue);
        }

        if (issues.Count > 0)
            return ValidationOutcome.Failed(new ValidationReport(issues));

        ArchetypeGraph archetypeGraph = new(nodes, edges, ComputeGraphHash(nodes, edges, nodeDescriptorsByNodeId));
        return ValidationOutcome.Passed(new ValidatedGraph(archetypeGraph));
    }

    // Load-time hash check (D-GE-030, D-GE-060). Recomputes the hash from
    // the graph data + resolved node descriptors. Match: fast-wrap in
    // ValidatedGraph. Mismatch: full revalidation - structural checks may
    // also fail. Failure: return report.
    internal static ValidationOutcome VerifyGraphHash(ArchetypeGraph graph, NodeRegistry nodeRegistry)
    {
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = [];
        foreach (GraphNode node in graph.Nodes)
            nodeDescriptorsByNodeId[node.NodeId] = ResolveNodeDescriptor(node, nodeRegistry);

        string computedHash = ComputeGraphHash(graph.Nodes, graph.Edges, nodeDescriptorsByNodeId);

        if (computedHash == graph.GraphHash)
            return ValidationOutcome.Passed(new ValidatedGraph(graph));

        // Hash mismatch: the graph was modified after validation. Route to
        // full validation - structural checks may also fail.
        return Validate(graph.Nodes, graph.Edges, nodeRegistry);
    }

    internal static ValidationIssue? CheckNodeTypeRegistered(GraphNode node, NodeDescriptor? descriptor)
    {
        return descriptor is not null ? null
            : new ValidationIssue(
            "node-type-registered",
            node.NodeId,
            $"node type '{node.NodeType}' is not registered",
            "Register/Install the node type or remove the node from the graph.");
    }

    // The edge references a node id that is absent from the graph - one or both.
    internal static ValidationIssue? CheckEdgeNodeIds(GraphEdge edge, bool sourceExists, bool targetExists)
    {
        if (sourceExists && targetExists)
            return null;

        string missing = !sourceExists && !targetExists
            ? $"'{edge.SourceNodeId}', '{edge.TargetNodeId}'"
            : !sourceExists
                ? $"'{edge.SourceNodeId}'"
                : $"'{edge.TargetNodeId}'";

        return new ValidationIssue(
            "edge-node-exists",
            IssueKey(edge),
            $"edge references node {missing} which does not exist in the graph",
            "Remove the edge or restore the node.");
    }

    // The edge's endpoint node exists but declares no port under the wired name - one or both.
    internal static ValidationIssue? CheckEdgePortNames(GraphEdge edge, PortDescriptor? sourcePort, PortDescriptor? targetPort)
    {
        if (sourcePort is not null && targetPort is not null)
            return null;

        string missing = sourcePort is null && targetPort is null
            ? $"on '{edge.SourceNodeId}': '{edge.SourcePort}', on '{edge.TargetNodeId}': '{edge.TargetPort}'"
            : sourcePort is null
                ? $"on '{edge.SourceNodeId}': '{edge.SourcePort}'"
                : $"on '{edge.TargetNodeId}': '{edge.TargetPort}'";

        return new ValidationIssue(
            "edge-port-exists",
            IssueKey(edge),
            $"edge references port {missing} which does not exist on the node",
            "Rewire the edge to an existing port or remove the edge.");
    }

    internal static ValidationIssue? CheckEdgeTypeMatch(GraphEdge edge, PortDescriptor sourcePort, PortDescriptor targetPort)
    {
        return sourcePort.TypeName == targetPort.TypeName ? null
            : new ValidationIssue(
                "edge-type-match",
                IssueKey(edge),
                $"port type mismatch: '{sourcePort.TypeName}' cannot feed '{targetPort.TypeName}'",
                "Wire ports carrying the same type name.");
    }

    private static NodeDescriptor? ResolveNodeDescriptor(GraphNode node, NodeRegistry nodeRegistry)
    {
        if (!nodeRegistry.Has(node.NodeType))
            return null;

        return nodeRegistry.Resolve(node.NodeType).Descriptor;
    }

    private static (NodeDescriptor? Source, NodeDescriptor? Target) ResolveEdgeNodeDescriptors(GraphEdge edge, Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        nodeDescriptorsByNodeId.TryGetValue(edge.SourceNodeId, out NodeDescriptor? source);
        nodeDescriptorsByNodeId.TryGetValue(edge.TargetNodeId, out NodeDescriptor? target);

        return (source, target);
    }

    private static (bool SourceExists, bool TargetExists) ResolveEdgeEndpointExistence(GraphEdge edge, Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        return (nodeDescriptorsByNodeId.ContainsKey(edge.SourceNodeId), nodeDescriptorsByNodeId.ContainsKey(edge.TargetNodeId));
    }

    private static (PortDescriptor? Source, PortDescriptor? Target) ResolveEdgePortDescriptors(GraphEdge edge, NodeDescriptor source, NodeDescriptor target)
    {
        PortDescriptor? sourcePort = source.OutputPorts.FirstOrDefault(p => p.Name == edge.SourcePort);
        PortDescriptor? targetPort = target.InputPorts.FirstOrDefault(p => p.Name == edge.TargetPort);

        return (sourcePort, targetPort);
    }

    private static string ComputeGraphHash(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        object payload = new
        {
            nodes = nodes
                .OrderBy(n => n.NodeId)
                .Select(n => new { n.NodeId, n.NodeType, Config = n.Config }),
            edges = edges
                .OrderBy(e => e.SourceNodeId)
                .ThenBy(e => e.SourcePort)
                .ThenBy(e => e.TargetNodeId)
                .ThenBy(e => e.TargetPort)
                .Select(e => new { e.SourceNodeId, e.SourcePort, e.TargetNodeId, e.TargetPort }),
            nodeDescriptors = nodeDescriptorsByNodeId.Values
                .Where(d => d is not null)
                .Select(d => d!)
                .DistinctBy(d => d.NodeType)
                .OrderBy(d => d.NodeType),
        };

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(payload);
        return Convert.ToHexString(SHA256.HashData(json)).ToLowerInvariant();
    }

    private static string IssueKey(GraphEdge edge) =>
        $"{edge.SourceNodeId}.{edge.SourcePort}->{edge.TargetNodeId}.{edge.TargetPort}";
}
