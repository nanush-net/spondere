using System.Security.Cryptography;
using System.Text.Json;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Projections;
using Spondere.Abstractions.Types;
using Spondere.Config;
using Spondere.Core.Config;
using Spondere.Core.Entities;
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
    /// <remarks>
    /// The graph's structure, its projections, and its control trigger bindings are validated together, because
    /// the three together are what the archetype means.
    /// The control binding checks read control descriptors through <paramref name="controlsByProjectionId"/>, which
    /// the caller supplies from its projection registry. When it is null the descriptor-dependent checks do not
    /// run: a control id cannot be resolved without the descriptors that declare it, and the caller's registry is
    /// the only source of them.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeRegistry">The registry the node types resolve against.</param>
    /// <param name="typeRegistry">The registry the port types resolve against.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <returns>A passing outcome carrying the validated graph, or a failing outcome carrying every issue found.</returns>
    public static ValidationOutcome Validate(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        NodeRegistry nodeRegistry,
        TypeRegistry typeRegistry,
        IReadOnlyList<string>? projections = null,
        ControlTriggerBindings? controlTriggerBindings = null,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId = null)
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

        issues.AddRange(CheckControlBindings(
            controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId));

        if (issues.Count > 0)
            return ValidationOutcome.Failed(new ValidationReport(issues));

        ArchetypeGraph archetypeGraph = new(
            nodes,
            edges,
            ComputeGraphHash(nodes, edges, nodeDescriptorsByNodeId, projections, controlTriggerBindings));
        return ValidationOutcome.Passed(new ValidatedGraph(archetypeGraph));
    }

    /// <summary>Verifies a stored graph against its recorded hash.</summary>
    /// <remarks>
    /// The hash is recomputed from the graph data, the resolved node descriptors, the archetype's projections, and
    /// its control trigger bindings. A match wraps the graph in a validated graph directly. A mismatch means the
    /// graph or its bindings were modified after validation, so the graph is validated in full, where the
    /// structural and binding checks may also fail.
    /// </remarks>
    /// <param name="graph">The stored graph.</param>
    /// <param name="nodeRegistry">The registry the node types resolve against.</param>
    /// <param name="typeRegistry">The registry the port types resolve against.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <returns>A passing outcome carrying the validated graph, or a failing outcome carrying the issues.</returns>
    internal static ValidationOutcome VerifyGraphHash(
        ArchetypeGraph graph,
        NodeRegistry nodeRegistry,
        TypeRegistry typeRegistry,
        IReadOnlyList<string>? projections = null,
        ControlTriggerBindings? controlTriggerBindings = null,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId = null)
    {
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = ResolveNodeDescriptors(graph.Nodes, nodeRegistry);

        string computedHash = ComputeGraphHash(
            graph.Nodes, graph.Edges, nodeDescriptorsByNodeId, projections, controlTriggerBindings);

        if (computedHash == graph.GraphHash)
            return ValidationOutcome.Passed(new ValidatedGraph(graph));

        return Validate(
            graph.Nodes,
            graph.Edges,
            nodeRegistry,
            typeRegistry,
            projections,
            controlTriggerBindings,
            controlsByProjectionId);
    }

    /// <summary>Runs one named check across the whole archetype.</summary>
    /// <remarks>
    /// The UI calls a single check in real time while the graph is being edited. An unknown check name is a
    /// wiring defect.
    /// The control binding checks read the archetype's projections and bindings, so they run against the whole
    /// archetype rather than a bare graph. Each answers with the first defect it finds, so a single call reports
    /// one issue per check; the full validation reports every one.
    /// </remarks>
    /// <param name="checkName">Name of the check to run.</param>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeRegistry">The registry the node types resolve against.</param>
    /// <param name="typeRegistry">The registry the port types resolve against.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <returns>The first issue the check found, or null when the check passed.</returns>
    /// <exception cref="ArgumentException"><paramref name="checkName"/> names no check.</exception>
    internal static ValidationIssue? RunCheck(
        string checkName,
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        NodeRegistry nodeRegistry,
        TypeRegistry typeRegistry,
        IReadOnlyList<string>? projections = null,
        ControlTriggerBindings? controlTriggerBindings = null,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId = null)
    {
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = ResolveNodeDescriptors(nodes, nodeRegistry);

        return checkName switch
        {
            "node-type-registered" => RunNodeTypeRegistered(nodes, nodeDescriptorsByNodeId),
            "edge-node-exists" => RunEdgeNodeExists(edges, nodeDescriptorsByNodeId),
            "edge-port-exists" => RunEdgePortExists(edges, nodeDescriptorsByNodeId),
            "edge-type-match" => RunEdgeTypeMatch(edges, nodeDescriptorsByNodeId),
            "config-value-kind" => RunConfigValueKind(nodes, nodeDescriptorsByNodeId, typeRegistry),
            "control-binding-control-id" => RunControlBinding(
                controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId,
                issue => issue.Check == "control-binding-control-id"),
            "control-binding-node-exists" => RunControlBinding(
                controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId,
                issue => issue.Check == "control-binding-node-exists"),
            "control-binding-payload-type" => RunControlBinding(
                controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId,
                issue => issue.Check == "control-binding-payload-type"),
            "control-binding-node-unique" => RunControlBinding(
                controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId,
                issue => issue.Check == "control-binding-node-unique"),
            _ => throw new ArgumentException($"Unknown check '{checkName}'.", nameof(checkName)),
        };
    }

    /// <summary>Runs the control binding checks and returns the first issue of one check.</summary>
    /// <remarks>
    /// The binding checks are set-level, so they run together and the caller takes the first issue of the one
    /// check it asked for. The issues are keyed on null: a binding is archetype-level data, so there is no node
    /// for a per-node surface to mark.
    /// </remarks>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="matches">Selects the issues belonging to the check being run.</param>
    /// <returns>The first issue of the selected check, or null when that check passed.</returns>
    private static ValidationIssue? RunControlBinding(
        ControlTriggerBindings? controlTriggerBindings,
        IReadOnlyList<string>? projections,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        Func<ValidationIssue, bool> matches)
    {
        IReadOnlyList<ValidationIssue> issues = CheckControlBindings(
            controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId);

        return issues.FirstOrDefault(matches);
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

    /// <summary>Checks every control trigger binding against the graph and the declared projections.</summary>
    /// <remarks>
    /// Each binding is checked for a control id a declared projection actually declares, for a trigger node that
    /// exists in the graph and accepts a trigger invocation, and for a payload type the bound node's output ports
    /// carry. The bindings are then checked as a set for a node bound twice within one projection.
    /// A binding whose control id does not resolve to exactly one declared projection cannot be placed, so its
    /// node-level checks are skipped: the resolution is the defect the author acts on.
    /// </remarks>
    /// <param name="controlTriggerBindings">The archetype's control trigger bindings, or null when it binds none.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <returns>One issue per defect found. Empty when every binding holds.</returns>
    private static IReadOnlyList<ValidationIssue> CheckControlBindings(
        ControlTriggerBindings? controlTriggerBindings,
        IReadOnlyList<string>? projections,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        List<ValidationIssue> issues = [];

        if (controlTriggerBindings is null || controlsByProjectionId is null)
            return issues;

        List<(ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> placed = [];

        foreach (ControlTriggerBinding binding in controlTriggerBindings.Bindings)
        {
            IReadOnlyList<(string ProjectionId, ProjectionControlDescriptor Descriptor)> declaring =
                ConfigSurfaceExtractor.ResolveDeclaringDescriptors(
                    binding.ControlId, projections, controlsByProjectionId);

            ValidationIssue? referentIssue = CheckControlBindingControlId(binding, declaring);
            if (referentIssue is not null)
            {
                issues.Add(referentIssue);
                continue;
            }

            (string projectionId, ProjectionControlDescriptor descriptor) = declaring[0];
            placed.Add((binding, projectionId, descriptor));

            nodeDescriptorsByNodeId.TryGetValue(binding.TriggerNodeId, out NodeDescriptor? triggerDescriptor);

            ValidationIssue? nodeIssue = CheckControlBindingNodeId(binding, triggerDescriptor);
            if (nodeIssue is not null)
            {
                issues.Add(nodeIssue);
                continue;
            }

            ValidationIssue? payloadIssue = CheckControlBindingPayloadType(binding, descriptor, triggerDescriptor!);
            if (payloadIssue is not null)
                issues.Add(payloadIssue);
        }

        issues.AddRange(CheckControlBindingNodeUnique(placed));

        return issues;
    }

    /// <summary>Checks that a binding's control id names a control on exactly one declared projection.</summary>
    /// <param name="binding">The binding to check.</param>
    /// <param name="declaring">Every declared projection whose definition declares the binding's control id.</param>
    /// <returns>An issue when the control id resolves to no projection or to more than one, or null when it resolves to exactly one.</returns>
    private static ValidationIssue? CheckControlBindingControlId(
        ControlTriggerBinding binding,
        IReadOnlyList<(string ProjectionId, ProjectionControlDescriptor Descriptor)> declaring)
    {
        if (declaring.Count == 1)
            return null;

        if (declaring.Count == 0)
        {
            return new ValidationIssue(
                "control-binding-control-id",
                null,
                $"control '{binding.ControlId}' is not declared by any projection the archetype uses",
                "Declare the projection that carries the control, or bind a control the declared projections declare.");
        }

        string projectionIds = string.Join("', '", declaring.Select(d => d.ProjectionId));
        return new ValidationIssue(
            "control-binding-control-id",
            null,
            $"control '{binding.ControlId}' is declared by more than one projection: '{projectionIds}'",
            "Give each projection's controls distinct ids, so a binding names one control.");
    }

    /// <summary>Checks that a binding's trigger node exists in the graph and accepts a trigger invocation.</summary>
    /// <remarks>
    /// A node that exists but does not declare itself a trigger cannot be invoked: the engine delivers an external
    /// invocation only to a trigger node, so a binding to any other node would never fire.
    /// </remarks>
    /// <param name="binding">The binding to check.</param>
    /// <param name="triggerDescriptor">The bound node's descriptor, or null when the graph has no such node.</param>
    /// <returns>An issue naming the missing node or the non-trigger node, or null when the node can be invoked.</returns>
    private static ValidationIssue? CheckControlBindingNodeId(
        ControlTriggerBinding binding,
        NodeDescriptor? triggerDescriptor)
    {
        if (triggerDescriptor is null)
        {
            return new ValidationIssue(
                "control-binding-node-exists",
                null,
                $"control '{binding.ControlId}' is bound to node '{binding.TriggerNodeId}', which does not exist in the graph",
                "Bind the control to a trigger node in the graph, or add the node the binding names.");
        }

        if (!triggerDescriptor.IsTrigger)
        {
            return new ValidationIssue(
                "control-binding-node-exists",
                null,
                $"control '{binding.ControlId}' is bound to node '{binding.TriggerNodeId}', which is not a trigger",
                "Bind the control to a trigger node, or replace the node with a trigger that takes the control's payload.");
        }

        return null;
    }

    /// <summary>Checks that the bound node can carry the payload type the control produces.</summary>
    /// <remarks>
    /// The control declares the graph type its payload carries, and the trigger node declares the graph type it
    /// emits on each output port. The check matches the two type names directly, the same way the edge type check
    /// matches port type names, so a trigger node built against any graph type is checkable without a mapping
    /// between CLR types and graph types: both sides already name graph types.
    /// The activation signal is not a payload. A trigger that emits only the activation signal carries no data, so
    /// a control with a payload cannot be bound to it.
    /// </remarks>
    /// <param name="binding">The binding to check.</param>
    /// <param name="controlDescriptor">The control's controlDescriptor.</param>
    /// <param name="triggerDescriptor">The bound trigger node's controlDescriptor.</param>
    /// <returns>An issue naming the payload type the node does not carry, or null when an output port carries it.</returns>
    private static ValidationIssue? CheckControlBindingPayloadType(
        ControlTriggerBinding binding,
        ProjectionControlDescriptor controlDescriptor,
        NodeDescriptor triggerDescriptor)
    {
        bool carriesPayload = triggerDescriptor.OutputPorts
            .Any(port => port.TypeName == controlDescriptor.PayloadTypeName);

        if (carriesPayload)
            return null;

        string carriedTypes = string.Join("', '", triggerDescriptor.OutputPorts.Select(port => port.TypeName));
        return new ValidationIssue(
            "control-binding-payload-type",
            null,
            $"control '{binding.ControlId}' produces '{controlDescriptor.PayloadTypeName}', which node '{binding.TriggerNodeId}' does not output (it outputs '{carriedTypes}')",
            "Bind the control to a trigger node whose output port carries the control's payload type.");
    }

    /// <summary>Checks that no two controls of one projection bind the same node.</summary>
    /// <remarks>
    /// A node receives one invocation per fire, so two controls of one projection bound to it would fire the same
    /// node for two different inputs with no way to tell them apart. The same node bound by two different
    /// projections is allowed: each projection fires its own run.
    /// </remarks>
    /// <param name="placed">The bindings whose control id resolved to exactly one declared projection.</param>
    /// <returns>One issue per binding that repeats a node already bound within its projection. Empty when every node is bound once per projection.</returns>
    private static IReadOnlyList<ValidationIssue> CheckControlBindingNodeUnique(
        IReadOnlyList<(ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> placed)
    {
        List<ValidationIssue> issues = [];

        foreach (IGrouping<string, (ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> byProjection
                 in placed.GroupBy(entry => entry.ProjectionId))
        {
            foreach (IGrouping<string, (ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> byNode
                     in byProjection.GroupBy(entry => entry.Binding.TriggerNodeId))
            {
                if (byNode.Count() < 2)
                    continue;

                string controlIds = string.Join("', '", byNode.Select(entry => entry.Binding.ControlId));
                issues.Add(new ValidationIssue(
                    "control-binding-node-unique",
                    null,
                    $"node '{byNode.Key}' is bound more than once in projection '{byProjection.Key}' by controls '{controlIds}'",
                    "Bind each control to its own trigger node within a projection."));
            }
        }

        return issues;
    }

    /// <summary>Computes the graph's fingerprint.</summary>
    /// <remarks>
    /// The hash covers the ordered node and edge data, the resolved node descriptors, the archetype's projections,
    /// and its control trigger bindings. Node type names come from the graph data; the descriptor does not carry
    /// its own type name. Nodes and edges are ordered so the hash does not depend on the order they were authored
    /// in.
    /// The descriptor half covers everything about a node type that a validated graph depends on: its ports,
    /// its value fields, whether it is a trigger, and its version. A node type that gains a value field, or
    /// changes version, changes what the graph means, so a stored graph carrying the old fingerprint is
    /// revalidated instead of running against a surface validation never saw.
    /// Projections and bindings are covered because they are what the archetype means alongside its topology:
    /// adding or dropping a projection changes which views the graph feeds, and adding, retargeting, or dropping a
    /// binding changes which control fires which node. A stored archetype whose bindings changed carries a stale
    /// fingerprint and is revalidated.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <returns>The lower-case hexadecimal SHA-256 hash of the graph's structure. Never null.</returns>
    private static string ComputeGraphHash(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        IReadOnlyList<string>? projections,
        ControlTriggerBindings? controlTriggerBindings)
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
            projections = (projections ?? [])
                .OrderBy(projectionId => projectionId),
            controlTriggerBindings = (controlTriggerBindings?.Bindings ?? [])
                .OrderBy(binding => binding.ControlId)
                .ThenBy(binding => binding.TriggerNodeId)
                .Select(binding => new { binding.ControlId, binding.TriggerNodeId }),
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
