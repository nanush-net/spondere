using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Projections;
using Spondere.Client.Config;
using Spondere.Client.Config.Registries;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Checks a graph's structure and produces a validated graph the runtime accepts.</summary>
/// <remarks>
/// The checks cover node type registration, edge endpoint existence, edge port existence, port type
/// matching, and whether a node's config choices fit the value kinds its input types and value fields
/// carry. A graph that passes every check is wrapped in a validated graph together with its computed hash.
/// </remarks>
internal static class GraphValidator
{
    /// <summary>The validated graph the validator hands to the runtime.</summary>
    /// <remarks>
    /// The class is private so that only the validator can create one. The rest of the process reads it through
    /// IValidatedGraph. The loop entries and the back-edge keys come from validation, so the runtime does not
    /// compute loop structure itself.
    /// </remarks>
    private sealed class ValidatedGraph : IValidatedGraph
    {
        /// <summary>The validated graph data.</summary>
        public ArchetypeGraph ArchetypeGraph { get; }

        /// <summary>The validated graph's nodes.</summary>
        public IReadOnlyList<GraphNode> Nodes => ArchetypeGraph.Nodes;

        /// <summary>The validated graph's edges.</summary>
        public IReadOnlyList<GraphEdge> Edges => ArchetypeGraph.Edges;

        /// <summary>The validated graph's fingerprint.</summary>
        public string GraphHash => ArchetypeGraph.GraphHash;

        /// <summary>The loop entries enclosing each node, keyed by node id.</summary>
        /// <remarks>
        /// Answers "which loops does this node sit inside?" - the question the runtime asks when it builds a
        /// node's loop context. The entries are ordered outermost first. A node outside every loop has no entry.
        /// The lookup is derived from the graph's nodes and edges, which the graph hash already covers, so it is
        /// not part of the fingerprint.
        /// </remarks>
        public IReadOnlyDictionary<string, IReadOnlyList<string>> LoopEntryIdsByNodeId { get; }

        /// <summary>The keys of the edges that close a loop.</summary>
        /// <value>
        /// The graph's back-edges, keyed the way a validation issue keys an edge. Empty when the graph has no loops.
        /// </value>
        /// <remarks>
        /// A back-edge is found by loop shape, which takes the node types into account, so it is not something a
        /// surface can read off the graph data. It travels with the validated graph for the same reason the loop
        /// membership does: validation worked it out once, and the surfaces read the answer.
        /// </remarks>
        public IReadOnlyList<string> BackEdgeKeys { get; }

        /// <summary>Creates a validated graph.</summary>
        /// <param name="archetypeGraph">The validated graph data.</param>
        /// <param name="loopEntryIdsByNodeId">The loop entries enclosing each node, outermost first.</param>
        /// <param name="backEdgeKeys">The keys of the edges that close a loop.</param>
        public ValidatedGraph(
            ArchetypeGraph archetypeGraph,
            IReadOnlyDictionary<string, IReadOnlyList<string>> loopEntryIdsByNodeId,
            IReadOnlyList<string> backEdgeKeys)
        {
            ArchetypeGraph = archetypeGraph;
            LoopEntryIdsByNodeId = loopEntryIdsByNodeId;
            BackEdgeKeys = backEdgeKeys;
        }
    }

    /// <summary>Validates a graph in full.</summary>
    /// <remarks>
    /// The graph's structure, the variables it declares, its projections, and its control trigger bindings are
    /// validated together, because together they are what the archetype means.
    /// The control binding checks read control descriptors through <paramref name="controlsByProjectionId"/>, which
    /// the caller supplies from its projection registry. When it is null the descriptor-dependent checks do not
    /// run: a control id cannot be resolved without the descriptors that declare it, and the caller's registry is
    /// the only source of them.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeRegistry">The registry the node types resolve against.</param>
    /// <param name="graphTypeRegistry">The registry the port types resolve against.</param>
    /// <param name="variables">The variables the graph declares.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <returns>A passing outcome carrying the validated graph, or a failing outcome carrying every issue found.</returns>
    public static ValidationOutcome Validate(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        IReadOnlyList<VariableDeclaration> variables,
        IReadOnlyList<string>? projections = null,
        ControlTriggerBindings? controlTriggerBindings = null,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId = null)
    {
        List<ValidationIssue> issues = [];
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = NodeDescriptorResolver.ResolveNodeDescriptors(nodes, nodeRegistry);

        // Built once and shared: every check names a node the way the canvas does, and resolving the labels per
        // check would recompute the same dictionary four times.
        Dictionary<string, string> labelsByNodeId = NodeLabel.Build(nodes);

        foreach (GraphNode node in nodes)
        {
            ValidationIssue? issue = NodeRegistrationChecks.CheckNodeTypeRegistered(node, nodeDescriptorsByNodeId[node.NodeId]);
            if (issue is not null)
            {
                issues.Add(issue);
                continue;
            }

            issues.AddRange(ConfigValueKindChecks.CheckConfigValueKinds(node, nodeDescriptorsByNodeId[node.NodeId]!, graphTypeRegistry));
        }

        foreach (GraphEdge edge in edges)
        {
            (bool sourceExists, bool targetExists) = NodeDescriptorResolver.ResolveEdgeEndpointExistence(edge, nodeDescriptorsByNodeId);

            ValidationIssue? endpointsIssue = EdgeChecks.CheckEdgeNodeIds(edge, sourceExists, targetExists, labelsByNodeId);
            if (endpointsIssue is not null)
            {
                issues.Add(endpointsIssue);
                continue;
            }

            (NodeDescriptor? source, NodeDescriptor? target) = NodeDescriptorResolver.ResolveEdgeNodeDescriptors(edge, nodeDescriptorsByNodeId);

            (PortDescriptor? sourcePort, PortDescriptor? targetPort) = NodeDescriptorResolver.ResolveEdgePortDescriptors(edge, source!, target!);
            if (sourcePort is null || targetPort is null)
            {
                issues.Add(EdgeChecks.CheckEdgePortNames(edge, sourcePort, targetPort, labelsByNodeId)!);
                continue;
            }

            ValidationIssue? issue = EdgeChecks.CheckEdgeTypeMatch(edge, sourcePort, targetPort);
            if (issue is not null)
                issues.Add(issue);
        }

        issues.AddRange(ControlBindingChecks.CheckControlBindings(
            controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId, labelsByNodeId));

        issues.AddRange(VariableChecks.CheckDeclarations(variables));
        issues.AddRange(VariableChecks.CheckReferences(nodes, variables, nodeDescriptorsByNodeId));
        issues.AddRange(VariableChecks.CheckWriters(nodes, variables, nodeDescriptorsByNodeId));

        issues.AddRange(SeedSourceChecks.CheckSeededSourcePortSharing(
            nodes, edges, nodeDescriptorsByNodeId, nodeRegistry));

        LoopBlockStructure.GraphLoopTopologies loopTopologies =
            LoopBlockStructure.GraphLoopTopologies.Compute(nodes, edges);
        issues.AddRange(LoopChecks.CheckAllLoopChecks(nodes, edges, nodeDescriptorsByNodeId, loopTopologies, nodeRegistry));

        if (issues.Count > 0)
            return ValidationOutcome.Failed(new ValidationReport(issues));

        ArchetypeGraph archetypeGraph = new(
            nodes,
            edges,
            GraphHash.ComputeGraphHash(
                nodes, edges, nodeDescriptorsByNodeId, variables, projections, controlTriggerBindings),
            variables);

        return ValidationOutcome.Passed(new ValidatedGraph(
            archetypeGraph,
            LoopBlockStructure.ComputeEnclosingLoopEntryIds(loopTopologies.Blocks),
            LoopBlockStructure.ComputeBackEdgeKeys(loopTopologies.BackEdges)));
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
    /// <param name="graphTypeRegistry">The registry the port types resolve against.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <returns>A passing outcome carrying the validated graph, or a failing outcome carrying the issues.</returns>
    internal static ValidationOutcome VerifyGraphHash(
        ArchetypeGraph graph,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        IReadOnlyList<string>? projections = null,
        ControlTriggerBindings? controlTriggerBindings = null,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId = null)
    {
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = NodeDescriptorResolver.ResolveNodeDescriptors(graph.Nodes, nodeRegistry);

        string computedHash = GraphHash.ComputeGraphHash(
            graph.Nodes, graph.Edges, nodeDescriptorsByNodeId, graph.Variables, projections, controlTriggerBindings);

        if (computedHash == graph.GraphHash)
        {
            LoopBlockStructure.GraphLoopTopologies topologies =
                LoopBlockStructure.GraphLoopTopologies.Compute(graph.Nodes, graph.Edges);

            ValidatedGraph validatedGraph = new ValidatedGraph(
                graph,
                LoopBlockStructure.ComputeEnclosingLoopEntryIds(topologies.Blocks),
                LoopBlockStructure.ComputeBackEdgeKeys(topologies.BackEdges));

            return ValidationOutcome.Passed(validatedGraph);
        }

        return Validate(
            graph.Nodes,
            graph.Edges,
            nodeRegistry,
            graphTypeRegistry,
            graph.Variables,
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
    /// <param name="graphTypeRegistry">The registry the port types resolve against.</param>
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
        GraphTypeRegistry graphTypeRegistry,
        IReadOnlyList<VariableDeclaration> variables,
        IReadOnlyList<string>? projections = null,
        ControlTriggerBindings? controlTriggerBindings = null,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId = null)
    {
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = NodeDescriptorResolver.ResolveNodeDescriptors(nodes, nodeRegistry);
        Dictionary<string, string> labelsByNodeId = NodeLabel.Build(nodes);

        return checkName switch
        {
            "node-type-registered" => CheckRunners.RunNodeTypeRegistered(nodes, nodeDescriptorsByNodeId),
            "edge-node-exists" => CheckRunners.RunEdgeNodeExists(edges, nodeDescriptorsByNodeId, labelsByNodeId),
            "edge-port-exists" => CheckRunners.RunEdgePortExists(edges, nodeDescriptorsByNodeId, labelsByNodeId),
            "edge-type-match" => CheckRunners.RunEdgeTypeMatch(edges, nodeDescriptorsByNodeId),
            "config-value-kind" => CheckRunners.RunConfigValueKind(nodes, nodeDescriptorsByNodeId, graphTypeRegistry),
            "control-binding-control-id" => CheckRunners.RunControlBinding(
                controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId, labelsByNodeId,
                issue => issue.Check == "control-binding-control-id"),
            "control-binding-node-exists" => CheckRunners.RunControlBinding(
                controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId, labelsByNodeId,
                issue => issue.Check == "control-binding-node-exists"),
            "control-binding-payload-type" => CheckRunners.RunControlBinding(
                controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId, labelsByNodeId,
                issue => issue.Check == "control-binding-payload-type"),
            "control-binding-node-unique" => CheckRunners.RunControlBinding(
                controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId, labelsByNodeId,
                issue => issue.Check == "control-binding-node-unique"),
            "loop-cycle" => CheckRunners.RunLoopCycle(nodes, edges),
            "loop-entry-source" => CheckRunners.RunLoopEntrySource(nodes, edges),
            "loop-exit-condition" => CheckRunners.RunLoopExitCondition(nodes, edges),
            "loop-exit-pairing" => CheckRunners.RunLoopExitPairing(nodes, edges),
            "loop-input-starvation" => CheckRunners.RunLoopInputStarvation(nodes, edges, nodeDescriptorsByNodeId, nodeRegistry),
            "seeded-source-port-sharing" => CheckRunners.RunSeededSourcePortSharing(nodes, edges, nodeDescriptorsByNodeId, nodeRegistry),
            "variable-id-unique" => VariableChecks.CheckDeclarations(variables)
                .FirstOrDefault(issue => issue.Check == "variable-id-unique"),
            "variable-name-unique" => VariableChecks.CheckDeclarations(variables)
                .FirstOrDefault(issue => issue.Check == "variable-name-unique"),
            "variable-reference" => VariableChecks.CheckReferences(nodes, variables, nodeDescriptorsByNodeId).FirstOrDefault(),
            "variable-writer" => VariableChecks.CheckWriters(nodes, variables, nodeDescriptorsByNodeId).FirstOrDefault(),
            _ => throw new ArgumentException($"Unknown check '{checkName}'.", nameof(checkName)),
        };
    }
}
