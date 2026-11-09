using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Projections;
using Spondere.Client.Config;
using Spondere.Client.Config.Registries;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Runs one check across a whole graph and answers with the first issue it finds.</summary>
/// <remarks>
/// The UI calls a single check in real time while the graph is being edited, so it wants one issue per call
/// rather than a full report. Each runner here wraps a check that reports every defect and takes the first one.
/// A check that cannot apply to an element skips it rather than reporting: an unregistered node type belongs to
/// the registration check, and an edge with a missing endpoint or port belongs to the check that owns that level.
/// </remarks>
internal static class CheckRunners
{
    /// <summary>Runs the node registration check across a graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    internal static ValidationIssue? RunNodeTypeRegistered(
        IReadOnlyList<GraphNode> nodes,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        foreach (GraphNode node in nodes)
        {
            ValidationIssue? issue = NodeRegistrationChecks.CheckNodeTypeRegistered(node, nodeDescriptorsByNodeId[node.NodeId]);
            if (issue is not null)
                return issue;
        }
        return null;
    }

    /// <summary>Runs the endpoint existence check across a graph.</summary>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    internal static ValidationIssue? RunEdgeNodeExists(
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        foreach (GraphEdge edge in edges)
        {
            (bool sourceExists, bool targetExists) = NodeDescriptorResolver.ResolveEdgeEndpointExistence(edge, nodeDescriptorsByNodeId);
            ValidationIssue? issue = EdgeChecks.CheckEdgeNodeIds(edge, sourceExists, targetExists, labelsByNodeId);
            if (issue is not null)
                return issue;
        }
        return null;
    }

    /// <summary>Runs the port existence check across a graph.</summary>
    /// <remarks>Port existence assumes the endpoint nodes exist. An edge with a missing endpoint belongs to the node existence check, so it is skipped here.</remarks>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    internal static ValidationIssue? RunEdgePortExists(
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        foreach (GraphEdge edge in edges)
        {
            if (!NodeDescriptorResolver.TryResolveEdgePorts(edge, nodeDescriptorsByNodeId, out PortDescriptor? sourcePort, out PortDescriptor? targetPort))
                continue;

            if (sourcePort is null || targetPort is null)
                return EdgeChecks.CheckEdgePortNames(edge, sourcePort, targetPort, labelsByNodeId);
        }
        return null;
    }

    /// <summary>Runs the type match check across a graph.</summary>
    /// <remarks>Type matching assumes both ports resolve. An edge with a missing port belongs to the port existence check, so it is skipped here.</remarks>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    internal static ValidationIssue? RunEdgeTypeMatch(
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        foreach (GraphEdge edge in edges)
        {
            if (!NodeDescriptorResolver.TryResolveEdgePorts(edge, nodeDescriptorsByNodeId, out PortDescriptor? sourcePort, out PortDescriptor? targetPort))
                continue;

            if (sourcePort is null || targetPort is null)
                continue;

            ValidationIssue? issue = EdgeChecks.CheckEdgeTypeMatch(edge, sourcePort, targetPort);
            if (issue is not null)
                return issue;
        }
        return null;
    }

    /// <summary>Runs the config value kind check across a graph.</summary>
    /// <remarks>An unregistered node type belongs to the registration check, so it is skipped here.</remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="graphTypeRegistry">The registry the port types resolve against.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    internal static ValidationIssue? RunConfigValueKind(
        IReadOnlyList<GraphNode> nodes,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        GraphTypeRegistry graphTypeRegistry)
    {
        foreach (GraphNode node in nodes)
        {
            if (nodeDescriptorsByNodeId[node.NodeId] is not { } descriptor)
                continue;

            ValidationIssue? issue = ConfigValueKindChecks.CheckConfigValueKinds(node, descriptor, graphTypeRegistry).FirstOrDefault();
            if (issue is not null)
                return issue;
        }
        return null;
    }

    /// <summary>Runs the illegal cycle check across a graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    internal static ValidationIssue? RunLoopCycle(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges)
        => LoopChecks.CheckIllegalCycle(
            nodes, edges, LoopBlockStructure.GraphLoopTopologies.Compute(nodes, edges)).FirstOrDefault();

    /// <summary>Runs the loop entry source check across a graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    internal static ValidationIssue? RunLoopEntrySource(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges)
        => LoopChecks.CheckLoopEntrySource(
            nodes, edges, LoopBlockStructure.GraphLoopTopologies.Compute(nodes, edges)).FirstOrDefault();

    /// <summary>Runs the loop exit condition check across a graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    internal static ValidationIssue? RunLoopExitCondition(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges)
        => LoopChecks.CheckLoopExitCondition(nodes, edges).FirstOrDefault();

    /// <summary>Runs the loop exit pairing check across a graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    internal static ValidationIssue? RunLoopExitPairing(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges)
        => LoopChecks.CheckLoopExitPairing(
            nodes, LoopBlockStructure.GraphLoopTopologies.Compute(nodes, edges)).FirstOrDefault();

    /// <summary>Runs the loop input starvation check across a graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="nodeLookup">The lookup the node types' declared defaults resolve against.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    internal static ValidationIssue? RunLoopInputStarvation(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        NodeRegistry nodeLookup)
        => LoopChecks.CheckLoopInputStarvation(
            nodes, edges, nodeDescriptorsByNodeId,
            LoopBlockStructure.GraphLoopTopologies.Compute(nodes, edges), nodeLookup).FirstOrDefault();

    /// <summary>Runs the seeded source port sharing check across a graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="nodeLookup">The lookup the node types' declared defaults resolve against.</param>
    /// <returns>The first issue found, or null when the check passed.</returns>
    internal static ValidationIssue? RunSeededSourcePortSharing(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        NodeRegistry nodeLookup)
        => SeedSourceChecks.CheckSeededSourcePortSharing(nodes, edges, nodeDescriptorsByNodeId, nodeLookup).FirstOrDefault();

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
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <param name="matches">Selects the issues belonging to the check being run.</param>
    /// <returns>The first issue of the selected check, or null when that check passed.</returns>
    internal static ValidationIssue? RunControlBinding(
        ControlTriggerBindings? controlTriggerBindings,
        IReadOnlyList<string>? projections,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        IReadOnlyDictionary<string, string> labelsByNodeId,
        Func<ValidationIssue, bool> matches)
    {
        IReadOnlyList<ValidationIssue> issues = ControlBindingChecks.CheckControlBindings(
            controlTriggerBindings, projections, controlsByProjectionId, nodeDescriptorsByNodeId, labelsByNodeId);

        return issues.FirstOrDefault(matches);
    }
}
