using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Projections;
using Spondere.Client.Config;
using Spondere.Client.Registries;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Checks a graph's structure and produces a validated graph the runtime accepts.</summary>
/// <remarks>
/// A graph is validated in full or one check at a time: <see cref="Validate"/> runs every check and hands
/// the passing graph to the runtime; <see cref="RunCheck"/> runs the one check the editor names. Both
/// paths call the same check functions, so a defect is reported the same way whichever path found it.
/// A graph that passes every check is wrapped in a validated graph together with its computed hash.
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
    /// The graph's structure, the variables it declares, its projections, its control trigger bindings, and its
    /// entry node are validated together, because together they are what the archetype means.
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
    /// <param name="entryNodeId">The entry node's trigger node id, or null when the archetype declares none.</param>
    /// <returns>A passing outcome carrying the validated graph, or a failing outcome carrying every issue found.</returns>
    public static ValidationResult Validate(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        IReadOnlyList<VariableDeclaration> variables,
        IReadOnlyList<string>? projections = null,
        ControlTriggerBindings? controlTriggerBindings = null,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId = null,
        string? entryNodeId = null)
    {
        List<ValidationIssue> issues = [];
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = NodeDescriptorResolver.ResolveNodeDescriptors(nodes, nodeRegistry);

        // Built once and shared: every check names a node the way the canvas does, and resolving the labels per
        // check would recompute the same dictionary for each one.
        Dictionary<string, string> labelsByNodeId = NodeLabel.Build(nodes);

        issues.AddRange(NodeRegistrationChecks.CheckNodeTypeRegistered(nodes, nodeDescriptorsByNodeId));
        issues.AddRange(ConfigValueKindChecks.CheckConfigValueKinds(nodes, nodeDescriptorsByNodeId, graphTypeRegistry));
        issues.AddRange(EdgeChecks.CheckEdgeNodeExists(edges, nodeDescriptorsByNodeId, labelsByNodeId));
        issues.AddRange(EdgeChecks.CheckEdgePortExists(edges, nodeDescriptorsByNodeId, labelsByNodeId));
        issues.AddRange(EdgeChecks.CheckEdgeTypeMatch(edges, nodeDescriptorsByNodeId));
        issues.AddRange(ControlBindingChecks.CheckControlBindingControlIdUnique(controlTriggerBindings, projections, controlsByProjectionId));
        issues.AddRange(ControlBindingChecks.CheckControlBindingNodeExists(controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId, labelsByNodeId));
        issues.AddRange(ControlBindingChecks.CheckControlBindingPayloadType(controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId, labelsByNodeId));
        issues.AddRange(ControlBindingChecks.CheckControlBindingNodeUnique(controlTriggerBindings, projections, controlsByProjectionId, labelsByNodeId));
        issues.AddRange(EntryNodeChecks.CheckEntryNodeExists(entryNodeId, nodeDescriptorsByNodeId, labelsByNodeId));
        issues.AddRange(EntryNodeChecks.CheckEntryNodePayloadType(entryNodeId, nodeDescriptorsByNodeId, labelsByNodeId));

        issues.AddRange(VariableChecks.CheckDeclarationDefaults(variables));
        issues.AddRange(VariableChecks.CheckDeclarationIdsUnique(variables));
        issues.AddRange(VariableChecks.CheckDeclarationNamesUnique(variables));
        issues.AddRange(VariableChecks.CheckReferences(nodes, variables, nodeDescriptorsByNodeId));
        issues.AddRange(VariableChecks.CheckWriters(nodes, variables, nodeDescriptorsByNodeId));

        LoopBlockStructure.GraphLoopTopologies loopTopologies =
            LoopBlockStructure.GraphLoopTopologies.ComputeLoopTopologies(nodes, edges);
        issues.AddRange(LoopChecks.CheckLoopCycle(nodes, edges, loopTopologies));
        issues.AddRange(LoopChecks.CheckLoopEntrySource(nodes, edges, loopTopologies));
        issues.AddRange(LoopChecks.CheckLoopExitCondition(nodes, edges));
        issues.AddRange(LoopChecks.CheckLoopExitPairing(nodes, loopTopologies));
        issues.AddRange(LoopChecks.CheckLoopInputStarvation(
            nodes, edges, nodeDescriptorsByNodeId, loopTopologies));

        if (issues.Count > 0)
            return ValidationResult.Failed(new ValidationReport(issues));

        string graphHash = GraphHash
            .ComputeGraphHash(nodes, edges, nodeDescriptorsByNodeId, variables, projections, controlTriggerBindings, entryNodeId);
        ArchetypeGraph archetypeGraph = new(
            nodes,
            edges,
            graphHash,
            variables);

        return ValidationResult.Passed(new ValidatedGraph(
            archetypeGraph,
            LoopBlockStructure.ComputeEnclosingLoopEntryIds(loopTopologies.Blocks),
            LoopBlockStructure.ComputeBackEdgeKeys(loopTopologies.BackEdges)));
    }

    /// <summary>Verifies a stored graph against its recorded hash.</summary>
    /// <remarks>
    /// The hash is recomputed from the graph data, the resolved node descriptors, the archetype's projections, its
    /// control trigger bindings, and its entry node.
    /// <para>A match proves the graph has not changed, and the graph is exactly what validation approved, so the
    /// graph is wrapped in a validated graph without running the checks again.</para>
    /// <para>A mismatch means the graph or its bindings were modified after validation, so the graph is validated
    /// in full, and any check may fail there.</para>
    /// <para>The loop entries and the back-edge keys that the validated graph carries are not part of the hash.
    /// Both are computed from the graph's nodes and edges. The hash already covers the nodes and edges, so a
    /// graph that matches its hash always gives the same loop structure.</para>
    /// </remarks>
    /// <param name="archetype">The archetype holding the graph.</param>
    /// <param name="nodeRegistry">The registry the node types resolve against.</param>
    /// <param name="graphTypeRegistry">The registry the port types resolve against.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <returns>A passing outcome carrying the validated graph, or a failing outcome carrying the issues.</returns>
    internal static ValidationResult VerifyGraphHash(
        Archetype archetype,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId = null)
    {
        ArchetypeGraph graph = archetype.Graph;
        IReadOnlyList<string>? projections = archetype.Projections;
        ControlTriggerBindings? controlTriggerBindings = archetype.ControlTriggerBindings;
        string? entryNodeId = archetype.EntryNodeId;

        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId =
            NodeDescriptorResolver.ResolveNodeDescriptors(graph.Nodes, nodeRegistry);

        string computedHash = GraphHash.ComputeGraphHash(
            graph.Nodes, graph.Edges, nodeDescriptorsByNodeId, graph.Variables, projections, controlTriggerBindings, entryNodeId);

        if (computedHash == graph.GraphHash)
        {
            LoopBlockStructure.GraphLoopTopologies topologies =
                LoopBlockStructure.GraphLoopTopologies.ComputeLoopTopologies(graph.Nodes, graph.Edges);

            ValidatedGraph validatedGraph = new ValidatedGraph(
                graph,
                LoopBlockStructure.ComputeEnclosingLoopEntryIds(topologies.Blocks),
                LoopBlockStructure.ComputeBackEdgeKeys(topologies.BackEdges));

            return ValidationResult.Passed(validatedGraph);
        }

        return Validate(
            graph.Nodes,
            graph.Edges,
            nodeRegistry,
            graphTypeRegistry,
            graph.Variables,
            projections,
            controlTriggerBindings,
            controlsByProjectionId,
            entryNodeId);
    }

    /// <summary>Runs one named check across the whole archetype.</summary>
    /// <remarks>
    /// The UI calls a single check in real time while the graph is being edited. An unknown check name is a
    /// wiring defect.
    /// The check functions are graph-scoped, so every check takes the whole graph's nodes and edges, and the
    /// binding checks additionally take the archetype's projections and bindings, because a binding is
    /// archetype-level data that a bare graph does not carry. A single call reports every issue of the one check
    /// it names, so a surface that runs a check sees all of that check's defects at once; the full validation
    /// reports every check's defects together.
    /// </remarks>
    /// <param name="checkName">Name of the check to run.</param>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeRegistry">The registry the node types resolve against.</param>
    /// <param name="graphTypeRegistry">The registry the port types resolve against.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <param name="entryNodeId">The entry node's trigger node id, or null when the archetype declares none.</param>
    /// <returns>Every issue the check found. Empty when the check passed.</returns>
    /// <exception cref="ArgumentException"><paramref name="checkName"/> names no check.</exception>
    internal static IReadOnlyList<ValidationIssue> RunCheck(
        string checkName,
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        IReadOnlyList<VariableDeclaration> variables,
        IReadOnlyList<string>? projections = null,
        ControlTriggerBindings? controlTriggerBindings = null,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId = null,
        string? entryNodeId = null)
    {
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId = NodeDescriptorResolver.ResolveNodeDescriptors(nodes, nodeRegistry);
        Dictionary<string, string> labelsByNodeId = NodeLabel.Build(nodes);

        return checkName switch
        {
            CheckNames.NodeTypeRegistered            => NodeRegistrationChecks.CheckNodeTypeRegistered(nodes, nodeDescriptorsByNodeId),
            CheckNames.EdgeNodeExists                => EdgeChecks.CheckEdgeNodeExists(edges, nodeDescriptorsByNodeId, labelsByNodeId),
            CheckNames.EdgePortExists                => EdgeChecks.CheckEdgePortExists(edges, nodeDescriptorsByNodeId, labelsByNodeId),
            CheckNames.EdgeTypeMatch                 => EdgeChecks.CheckEdgeTypeMatch(edges, nodeDescriptorsByNodeId),
            CheckNames.ConfigValueKind               => ConfigValueKindChecks.CheckConfigValueKinds(nodes, nodeDescriptorsByNodeId, graphTypeRegistry),
            CheckNames.ControlBindingControlIdUnique => ControlBindingChecks.CheckControlBindingControlIdUnique(controlTriggerBindings, projections, controlsByProjectionId),
            CheckNames.ControlBindingNodeExists      => ControlBindingChecks.CheckControlBindingNodeExists(controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId, labelsByNodeId),
            CheckNames.ControlBindingPayloadType     => ControlBindingChecks.CheckControlBindingPayloadType(controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId, labelsByNodeId),
            CheckNames.ControlBindingNodeUnique      => ControlBindingChecks.CheckControlBindingNodeUnique(controlTriggerBindings, projections, controlsByProjectionId, labelsByNodeId),
            CheckNames.EntryNodeExists               => EntryNodeChecks.CheckEntryNodeExists(entryNodeId, nodeDescriptorsByNodeId, labelsByNodeId),
            CheckNames.EntryNodePayloadType          => EntryNodeChecks.CheckEntryNodePayloadType(entryNodeId, nodeDescriptorsByNodeId, labelsByNodeId),
            CheckNames.LoopCycle                     => LoopChecks.CheckLoopCycle(nodes, edges, LoopBlockStructure.GraphLoopTopologies.ComputeLoopTopologies(nodes, edges)),
            CheckNames.LoopEntrySource               => LoopChecks.CheckLoopEntrySource(nodes, edges, LoopBlockStructure.GraphLoopTopologies.ComputeLoopTopologies(nodes, edges)),
            CheckNames.LoopExitCondition             => LoopChecks.CheckLoopExitCondition(nodes, edges),
            CheckNames.LoopExitPairing               => LoopChecks.CheckLoopExitPairing(nodes, LoopBlockStructure.GraphLoopTopologies.ComputeLoopTopologies(nodes, edges)),
            CheckNames.LoopInputStarvation           => LoopChecks.CheckLoopInputStarvation(nodes, edges, nodeDescriptorsByNodeId, LoopBlockStructure.GraphLoopTopologies.ComputeLoopTopologies(nodes, edges)),
            CheckNames.VariableDefaultRequired       => VariableChecks.CheckDeclarationDefaults(variables),
            CheckNames.VariableIdUnique              => VariableChecks.CheckDeclarationIdsUnique(variables),
            CheckNames.VariableNameUnique            => VariableChecks.CheckDeclarationNamesUnique(variables),
            CheckNames.VariableReference             => VariableChecks.CheckReferences(nodes, variables, nodeDescriptorsByNodeId),
            CheckNames.VariableWriter                => VariableChecks.CheckWriters(nodes, variables, nodeDescriptorsByNodeId),
            _ => throw new ArgumentException($"Unknown check '{checkName}'.", nameof(checkName)),
        };
    }
}
