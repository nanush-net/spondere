using System.Security.Cryptography;
using System.Text.Json;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Core.Graphs;
using Spondere.Engine.Registries;

namespace Spondere.Engine.Validation;

internal static class GraphValidator
{
    public static ValidationOutcome Validate(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, NodeRegistry nodeRegistry)
    {
        List<ValidationIssue> issues = [];
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = ResolveNodeDescriptors(nodes, nodeRegistry);

        foreach (GraphNode node in nodes)
        {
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
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = ResolveNodeDescriptors(graph.Nodes, nodeRegistry);

        string computedHash = ComputeGraphHash(graph.Nodes, graph.Edges, nodeDescriptorsByNodeId);

        if (computedHash == graph.GraphHash)
            return ValidationOutcome.Passed(new ValidatedGraph(graph));

        // Hash mismatch: the graph was modified after validation. Route to
        // full validation - structural checks may also fail.
        return Validate(graph.Nodes, graph.Edges, nodeRegistry);
    }

    // Run one named check across the whole graph, returning the first issue it
    // finds or null. The UI calls this in real time during editing; each check
    // is independently callable (D-GE-029). Unknown names are a wiring defect.
    internal static ValidationIssue? RunCheck(string checkName, IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, NodeRegistry nodeRegistry)
    {
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = ResolveNodeDescriptors(nodes, nodeRegistry);

        return checkName switch
        {
            "node-type-registered" => RunNodeTypeRegistered(nodes, nodeDescriptorsByNodeId),
            "edge-node-exists" => RunEdgeNodeExists(edges, nodeDescriptorsByNodeId),
            "edge-port-exists" => RunEdgePortExists(edges, nodeDescriptorsByNodeId),
            "edge-type-match" => RunEdgeTypeMatch(edges, nodeDescriptorsByNodeId),
            _ => throw new ArgumentException($"Unknown check '{checkName}'.", nameof(checkName)),
        };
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
        // D-GE-033: an input activation port accepts any type. Match when the
        // target is the ActivationSignal placeholder, or the names are equal.
        return targetPort.TypeName == typeof(Abstractions.Types.Resources.ActivationSignal).Name
            || sourcePort.TypeName == targetPort.TypeName ? null
            : new ValidationIssue(
                "edge-type-match",
                IssueKey(edge),
                $"port type mismatch: '{sourcePort.TypeName}' cannot feed '{targetPort.TypeName}'",
                "Wire ports carrying the same type name.");
    }

    private static ValidationIssue? RunNodeTypeRegistered(IReadOnlyList<GraphNode> nodes, Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        foreach (GraphNode node in nodes)
        {
            ValidationIssue? issue = CheckNodeTypeRegistered(node, nodeDescriptorsByNodeId[node.NodeId]);
            if (issue is not null)
                return issue;
        }
        return null;
    }

    private static ValidationIssue? RunEdgeNodeExists(IReadOnlyList<GraphEdge> edges, Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        foreach (GraphEdge edge in edges)
        {
            (bool sourceExists, bool targetExists) = ResolveEdgeEndpointExistence(edge, nodeDescriptorsByNodeId);
            ValidationIssue? issue = CheckEdgeNodeIds(edge, sourceExists, targetExists);
            if (issue is not null)
                return issue;
        }
        return null;
    }

    // Port existence assumes the endpoint nodes exist - edge-node-exists owns
    // the absent-node case, so an edge with a missing endpoint is skipped here.
    private static ValidationIssue? RunEdgePortExists(IReadOnlyList<GraphEdge> edges, Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        foreach (GraphEdge edge in edges)
        {
            if (!TryResolveEdgePorts(edge, nodeDescriptorsByNodeId, out PortDescriptor? sourcePort, out PortDescriptor? targetPort))
                continue;

            if (sourcePort is null || targetPort is null)
                return CheckEdgePortNames(edge, sourcePort, targetPort);
        }
        return null;
    }

    // Type match assumes both ports resolve - edge-port-exists owns the
    // absent-port case, so an edge with a missing port is skipped here.
    private static ValidationIssue? RunEdgeTypeMatch(IReadOnlyList<GraphEdge> edges, Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        foreach (GraphEdge edge in edges)
        {
            if (!TryResolveEdgePorts(edge, nodeDescriptorsByNodeId, out PortDescriptor? sourcePort, out PortDescriptor? targetPort))
                continue;

            if (sourcePort is null || targetPort is null)
                continue;

            ValidationIssue? issue = CheckEdgeTypeMatch(edge, sourcePort, targetPort);
            if (issue is not null)
                return issue;
        }
        return null;
    }

    // Resolve both endpoint ports for an edge. False when either endpoint node
    // is absent from the graph (the caller skips such edges).
    private static bool TryResolveEdgePorts(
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

    private static Dictionary<string, NodeDescriptor?> ResolveNodeDescriptors(IReadOnlyList<GraphNode> nodes, NodeRegistry nodeRegistry)
    {
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = [];
        foreach (GraphNode node in nodes)
            nodeDescriptorsByNodeId[node.NodeId] = ResolveNodeDescriptor(node, nodeRegistry);
        return nodeDescriptorsByNodeId;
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
        // Node type names come from the graph data (GraphNode.NodeType), not the
        // descriptor - the descriptor no longer carries its own type name.
        Dictionary<string, string> nodeTypeByNodeId = nodes.ToDictionary(n => n.NodeId, n => n.NodeType);

        object payload = new
        {
            nodes = nodes
                .OrderBy(n => n.NodeId)
                .Select(n => new { n.NodeId, n.NodeType }),
            edges = edges
                .OrderBy(e => e.SourceNodeId)
                .ThenBy(e => e.SourcePort)
                .ThenBy(e => e.TargetNodeId)
                .ThenBy(e => e.TargetPort)
                .Select(e => new { e.SourceNodeId, e.SourcePort, e.TargetNodeId, e.TargetPort }),
            nodeDescriptors = nodeDescriptorsByNodeId
                .Where(kvp => kvp.Value is not null)
                .Select(kvp => new
                {
                    NodeType = nodeTypeByNodeId.GetValueOrDefault(kvp.Key),
                    Ports = kvp.Value!.InputPorts
                        .Select(p => new { p.Name, p.TypeName, p.Direction, p.Required })
                        .OrderBy(p => p.Name),
                    OutputPorts = kvp.Value!.OutputPorts
                        .Select(p => new { p.Name, p.TypeName })
                        .OrderBy(p => p.Name),
                })
                .Where(x => x.NodeType is not null)
                .DistinctBy(x => x.NodeType)
                .OrderBy(x => x.NodeType),
        };

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(payload);
        return Convert.ToHexString(SHA256.HashData(json)).ToLowerInvariant();
    }

    private static string IssueKey(GraphEdge edge) =>
        $"{edge.SourceNodeId}.{edge.SourcePort}->{edge.TargetNodeId}.{edge.TargetPort}";
}
