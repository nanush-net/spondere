using System.Security.Cryptography;
using System.Text.Json;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Config;
using Spondere.Core.Graphs;
using Spondere.Engine.Registries;

namespace Spondere.Engine.Validation;

/// <summary>Checks a graph's structure and produces the graph the runtime accepts.</summary>
/// <remarks>
/// The checks cover node type registration, edge endpoint existence, edge port existence, port type
/// matching, and whether a node's config choices fit the value kinds its input types and value fields
/// carry. A graph that passes every check is wrapped in a validated graph together with its computed hash.
/// </remarks>
internal static class GraphValidator
{
    /// <summary>Validates a graph in full.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeRegistry">The registry the node types resolve against.</param>
    /// <param name="typeRegistry">The registry the port types resolve against.</param>
    /// <returns>A passing outcome carrying the validated graph, or a failing outcome carrying every issue found.</returns>
    public static ValidationOutcome Validate(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        NodeRegistry nodeRegistry,
        TypeRegistry typeRegistry)
    {
        List<ValidationIssue> issues = [];
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = ResolveNodeDescriptors(nodes, nodeRegistry);

        foreach (GraphNode node in nodes)
        {
            ValidationIssue? issue = CheckNodeTypeRegistered(node, nodeDescriptorsByNodeId[node.NodeId]);
            if (issue is not null)
            {
                issues.Add(issue);
                continue;
            }

            issues.AddRange(CheckConfigValueKinds(node, nodeDescriptorsByNodeId[node.NodeId]!, typeRegistry));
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

    /// <summary>Verifies a stored graph against its recorded hash.</summary>
    /// <remarks>
    /// The hash is recomputed from the graph data and the resolved node descriptors. A match wraps the graph
    /// in a validated graph directly. A mismatch means the graph was modified after validation, so the graph
    /// is validated in full, where the structural checks may also fail.
    /// </remarks>
    /// <param name="graph">The stored graph.</param>
    /// <param name="nodeRegistry">The registry the node types resolve against.</param>
    /// <param name="typeRegistry">The registry the port types resolve against.</param>
    /// <returns>A passing outcome carrying the validated graph, or a failing outcome carrying the issues.</returns>
    internal static ValidationOutcome VerifyGraphHash(ArchetypeGraph graph, NodeRegistry nodeRegistry, TypeRegistry typeRegistry)
    {
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = ResolveNodeDescriptors(graph.Nodes, nodeRegistry);

        string computedHash = ComputeGraphHash(graph.Nodes, graph.Edges, nodeDescriptorsByNodeId);

        if (computedHash == graph.GraphHash)
            return ValidationOutcome.Passed(new ValidatedGraph(graph));

        return Validate(graph.Nodes, graph.Edges, nodeRegistry, typeRegistry);
    }

    /// <summary>Runs one named check across the whole graph.</summary>
    /// <remarks>
    /// The UI calls a single check in real time while the graph is being edited. An unknown check name is a
    /// wiring defect.
    /// </remarks>
    /// <param name="checkName">Name of the check to run.</param>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeRegistry">The registry the node types resolve against.</param>
    /// <param name="typeRegistry">The registry the port types resolve against.</param>
    /// <returns>The first issue the check found, or null when the check passed.</returns>
    /// <exception cref="ArgumentException"><paramref name="checkName"/> names no check.</exception>
    internal static ValidationIssue? RunCheck(
        string checkName,
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        NodeRegistry nodeRegistry,
        TypeRegistry typeRegistry)
    {
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = ResolveNodeDescriptors(nodes, nodeRegistry);

        return checkName switch
        {
            "node-type-registered" => RunNodeTypeRegistered(nodes, nodeDescriptorsByNodeId),
            "edge-node-exists" => RunEdgeNodeExists(edges, nodeDescriptorsByNodeId),
            "edge-port-exists" => RunEdgePortExists(edges, nodeDescriptorsByNodeId),
            "edge-type-match" => RunEdgeTypeMatch(edges, nodeDescriptorsByNodeId),
            "config-value-kind" => RunConfigValueKind(nodes, nodeDescriptorsByNodeId, typeRegistry),
            _ => throw new ArgumentException($"Unknown check '{checkName}'.", nameof(checkName)),
        };
    }

    /// <summary>Checks that a node's type is registered.</summary>
    /// <param name="node">The node to check.</param>
    /// <param name="descriptor">The node type's descriptor, or null when the type is not registered.</param>
    /// <returns>An issue naming the unregistered type, or null when the type is registered.</returns>
    internal static ValidationIssue? CheckNodeTypeRegistered(GraphNode node, NodeDescriptor? descriptor)
    {
        return descriptor is not null ? null
            : new ValidationIssue(
            "node-type-registered",
            node.NodeId,
            $"node type '{node.NodeType}' is not registered",
            "Register/Install the node type or remove the node from the graph.");
    }

    /// <summary>Checks every input of a node against the value kind its type carries.</summary>
    /// <remarks>A type that is not registered belongs to the config extractor's issue, so it is skipped here rather than reported twice.</remarks>
    /// <param name="node">The node to check.</param>
    /// <param name="descriptor">The node type's descriptor.</param>
    /// <param name="typeRegistry">The registry the port types resolve against.</param>
    /// <returns>One issue per input whose config choices do not fit its type. Empty when every input fits.</returns>
    private static IReadOnlyList<ValidationIssue> CheckConfigValueKinds(
        GraphNode node,
        NodeDescriptor descriptor,
        TypeRegistry typeRegistry)
    {
        List<ValidationIssue> issues = [];

        foreach (PortDescriptor port in descriptor.InputPorts)
        {
            if (!typeRegistry.HasDefinition(port.TypeName))
                continue;

            ValidationIssue? issue = CheckConfigValueKind(node, port, typeRegistry.ResolveDefinition(port.TypeName));
            if (issue is not null)
                issues.Add(issue);
        }

        foreach (ValueFieldDescriptor field in descriptor.ValueFields ?? [])
        {
            if (!typeRegistry.HasDefinition(field.TypeName))
                continue;

            ValidationIssue? issue = CheckValueFieldConfigValueKind(node, field, typeRegistry.ResolveDefinition(field.TypeName));
            if (issue is not null)
                issues.Add(issue);
        }

        return issues;
    }

    /// <summary>Checks one value field against the value kind its type carries.</summary>
    /// <remarks>
    /// A value field surfaces unconditionally - it is not a port, so no edge can supply it, and the extractor
    /// emits it without consulting the node's surfacing list. Two authoring mistakes follow from that and are
    /// reported here. A field whose type carries no value kind cannot be supplied by config at all, so
    /// declaring it promises a value the pipeline can never deliver. A field name in the node's surfaced
    /// inputs is a no-op flag, because the field surfaces whether or not it is listed.
    /// </remarks>
    /// <param name="node">The node the field belongs to.</param>
    /// <param name="field">The value field to check.</param>
    /// <param name="typeDefinition">The field type's metadata.</param>
    /// <returns>An issue naming the mismatched choice, or null when the field fits its type.</returns>
    internal static ValidationIssue? CheckValueFieldConfigValueKind(
        GraphNode node,
        ValueFieldDescriptor field,
        TypeDefinition typeDefinition)
    {
        if (!typeDefinition.IsSurfaced)
        {
            return new ValidationIssue(
                "config-value-kind",
                $"{node.NodeId}.{field.Name}",
                $"value field '{field.Name}' carries type '{field.TypeName}', which takes no config value",
                "Remove the value field, or use a type that carries a pool reference or an embedded value.");
        }

        if (node.Config?.SurfacedInputs.Contains(field.Name) == true)
        {
            return new ValidationIssue(
                "config-value-kind",
                $"{node.NodeId}.{field.Name}",
                $"value field '{field.Name}' always surfaces, but the node lists it in its surfaced inputs",
                "Remove the field name from the node's surfaced inputs; a value field surfaces without being flagged.");
        }

        return null;
    }

    /// <summary>Checks one input's config choices against the value kind its type carries.</summary>
    /// <remarks>
    /// A type that carries no value kind never surfaces, so an author value on it has nowhere to be read. A
    /// pool type always surfaces, so a surfacing choice on it is redundant and reports instead of silently
    /// doing nothing. An embedded type leaves the choice to the author, so either shape is valid.
    /// </remarks>
    /// <param name="node">The node the input belongs to.</param>
    /// <param name="port">The input port to check.</param>
    /// <param name="typeDefinition">The port type's metadata.</param>
    /// <returns>An issue naming the mismatched choice, or null when the choice fits the type.</returns>
    internal static ValidationIssue? CheckConfigValueKind(GraphNode node, PortDescriptor port, TypeDefinition typeDefinition)
    {
        bool hasAuthorValue = node.Config?.Values.ContainsKey(port.Name) == true;
        bool authorSurfaced = node.Config?.SurfacedInputs.Contains(port.Name) == true;

        if (!typeDefinition.IsSurfaced && hasAuthorValue)
        {
            return new ValidationIssue(
                "config-value-kind",
                $"{node.NodeId}.{port.Name}",
                $"input '{port.Name}' carries type '{port.TypeName}', which takes no config value, but the node sets one",
                "Remove the value from the node config; this input is supplied by its port.");
        }

        if (typeDefinition.SupportsPool && authorSurfaced)
        {
            return new ValidationIssue(
                "config-value-kind",
                $"{node.NodeId}.{port.Name}",
                $"input '{port.Name}' carries pool type '{port.TypeName}', which always surfaces, but the node sets a surfacing choice",
                "Remove the input from the node's surfaced inputs; a pool input surfaces without being flagged.");
        }

        return null;
    }

    /// <summary>Checks that an edge's endpoint nodes exist in the graph.</summary>
    /// <param name="edge">The edge to check.</param>
    /// <param name="sourceExists">Whether the source node exists.</param>
    /// <param name="targetExists">Whether the target node exists.</param>
    /// <returns>An issue naming every missing endpoint, or null when both endpoints exist.</returns>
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

    /// <summary>Checks that an edge's endpoint nodes declare the wired ports.</summary>
    /// <param name="edge">The edge to check.</param>
    /// <param name="sourcePort">The resolved source port, or null when the node declares no port under the wired name.</param>
    /// <param name="targetPort">The resolved target port, or null when the node declares no port under the wired name.</param>
    /// <returns>An issue naming every missing port, or null when both ports exist.</returns>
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
                IssueKey(edge),
                $"port type mismatch: '{sourcePort.TypeName}' cannot feed '{targetPort.TypeName}'",
                "Wire ports carrying the same type name.");
    }

    /// <summary>Runs the config value kind check across a graph.</summary>
    /// <remarks>An unregistered node type belongs to the registration check, so it is skipped here.</remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="typeRegistry">The registry the port types resolve against.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    private static ValidationIssue? RunConfigValueKind(
        IReadOnlyList<GraphNode> nodes,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        TypeRegistry typeRegistry)
    {
        foreach (GraphNode node in nodes)
        {
            if (nodeDescriptorsByNodeId[node.NodeId] is not { } descriptor)
                continue;

            ValidationIssue? issue = CheckConfigValueKinds(node, descriptor, typeRegistry).FirstOrDefault();
            if (issue is not null)
                return issue;
        }
        return null;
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

    /// <summary>Runs the port existence check across a graph.</summary>
    /// <remarks>Port existence assumes the endpoint nodes exist. An edge with a missing endpoint belongs to the node existence check, so it is skipped here.</remarks>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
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

    /// <summary>Runs the type match check across a graph.</summary>
    /// <remarks>Type matching assumes both ports resolve. An edge with a missing port belongs to the port existence check, so it is skipped here.</remarks>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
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

    /// <summary>Resolves both endpoint ports of an edge.</summary>
    /// <param name="edge">The edge to resolve.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="sourcePort">The resolved source port, or null when the node declares no port under the wired name.</param>
    /// <param name="targetPort">The resolved target port, or null when the node declares no port under the wired name.</param>
    /// <returns>False when either endpoint node is absent from the graph, in which case the caller skips the edge; true otherwise.</returns>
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

    /// <summary>Computes the graph's fingerprint.</summary>
    /// <remarks>
    /// The hash covers the ordered node and edge data and the resolved node descriptors. Node type names come
    /// from the graph data; the descriptor does not carry its own type name. Nodes and edges are ordered so
    /// the hash does not depend on the order they were authored in.
    /// The descriptor half covers everything about a node type that a validated graph depends on: its ports,
    /// its value fields, whether it is a trigger, and its version. A node type that gains a value field, or
    /// changes version, changes what the graph means, so a stored graph carrying the old fingerprint is
    /// revalidated instead of running against a surface validation never saw.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <returns>The lower-case hexadecimal SHA-256 hash of the graph's structure. Never null.</returns>
    private static string ComputeGraphHash(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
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
                    kvp.Value!.NodeVersion,
                    kvp.Value!.IsTrigger,
                    Ports = kvp.Value!.InputPorts
                        .Select(p => new { p.Name, p.TypeName, p.Direction, p.Required })
                        .OrderBy(p => p.Name),
                    OutputPorts = kvp.Value!.OutputPorts
                        .Select(p => new { p.Name, p.TypeName })
                        .OrderBy(p => p.Name),
                    ValueFields = (kvp.Value!.ValueFields ?? [])
                        .Select(f => new { f.Name, f.TypeName })
                        .OrderBy(f => f.Name),
                })
                .Where(x => x.NodeType is not null)
                .DistinctBy(x => x.NodeType)
                .OrderBy(x => x.NodeType),
        };

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(payload);
        return Convert.ToHexString(SHA256.HashData(json)).ToLowerInvariant();
    }

    /// <summary>Builds the key that identifies an edge in a validation issue.</summary>
    /// <param name="edge">The edge to key.</param>
    /// <returns>The source node and port joined to the target node and port by an arrow. Never null.</returns>
    private static string IssueKey(GraphEdge edge) =>
        $"{edge.SourceNodeId}.{edge.SourcePort}->{edge.TargetNodeId}.{edge.TargetPort}";
}
