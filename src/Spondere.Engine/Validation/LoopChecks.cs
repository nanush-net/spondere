using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Core.Graphs;

namespace Spondere.Engine.Validation;

/// <summary>Checks that the only cycles in a graph are loop back-edges, and that a loop block is wired to iterate and to exit.</summary>
/// <remarks>
/// The cycle check runs with every back-edge removed, so the one legal cycle is invisible to it and only
/// authoring mistakes surface. The shape checks read the loop blocks those back-edges define, so a passing loop
/// is structurally able to iterate and structurally able to exit.
/// Whether a loop exits on a given run is runtime data. Validation names structure, not behavior.
/// Issue text names each node by its display name and the last four characters of its id, because the author
/// works from the canvas and never sees a node id on its own.
/// </remarks>
internal static class LoopChecks
{
    /// <summary>Checks that the graph carries no cycle outside a loop back-edge.</summary>
    /// <remarks>
    /// Walks the graph depth-first with the back-edges removed. An edge back to a node on the current path closes
    /// a cycle, and the check reports that edge - one edge of the cycle, which is what the reader rewires.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges, back-edges included.</param>
    /// <param name="topologies">The graph's loop blocks and back-edges.</param>
    /// <returns>The issue for the first illegal cycle found, or an empty list when none exists.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckIllegalCycle(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        LoopBlockStructure.GraphLoopTopologies topologies)
    {
        HashSet<GraphEdge> backEdgeSet = [.. topologies.BackEdges];

        Dictionary<string, List<GraphEdge>> edgesBySource = [];
        foreach (GraphEdge edge in edges)
        {
            if (backEdgeSet.Contains(edge))
                continue;

            if (!edgesBySource.TryGetValue(edge.SourceNodeId, out List<GraphEdge>? outEdges))
                edgesBySource[edge.SourceNodeId] = outEdges = [];
            outEdges.Add(edge);
        }

        Dictionary<string, string> labelsByNodeId = BuildLabels(nodes);

        HashSet<string> visited = [];
        HashSet<string> onStack = [];

        foreach (GraphNode node in nodes)
        {
            if (visited.Contains(node.NodeId))
                continue;

            ValidationIssue? issue = FindCycleFrom(node.NodeId, edgesBySource, labelsByNodeId, visited, onStack);
            if (issue is not null)
                return [issue];
        }

        return [];
    }

    /// <summary>Checks that every loop entry's input port has a source outside its own back-edge.</summary>
    /// <remarks>An entry fed only by its own back-edge can never start: the back-edge fires only after the loop's first pass completes.</remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="topologies">The graph's loop blocks and back-edges.</param>
    /// <returns>One issue per entry with no pre-loop source, or an empty list when every entry has one.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckLoopEntrySource(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        LoopBlockStructure.GraphLoopTopologies topologies)
    {
        HashSet<GraphEdge> backEdgeSet = [.. topologies.BackEdges];

        Dictionary<string, string> labelsByNodeId = BuildLabels(nodes);

        List<ValidationIssue> issues = [];

        foreach (GraphNode node in nodes)
        {
            if (node.NodeType != LoopNodeNames.EntryType)
                continue;

            bool hasSource = edges.Any(e =>
                e.TargetNodeId == node.NodeId
                && e.TargetPort == LoopNodeNames.EntryInputPort
                && !backEdgeSet.Contains(e));

            if (!hasSource)
                issues.Add(new ValidationIssue(
                    "loop-entry-source",
                    node.NodeId,
                    $"loop entry '{Label(node)}' has no source on its input port outside its own back-edge, so the loop can never start",
                    "Wire the pre-loop chain into the entry's input port."));
        }

        return issues;
    }

    /// <summary>Checks that every loop exit's condition port has a source.</summary>
    /// <remarks>A condition-less exit never fires: the last pass completes, the ready set empties, and the run ends completed with nothing in the stream explaining why.</remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <returns>One issue per exit with no condition source, or an empty list when every exit has one.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckLoopExitCondition(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges)
    {
        List<ValidationIssue> issues = [];

        foreach (GraphNode node in nodes)
        {
            if (node.NodeType != LoopNodeNames.ExitType)
                continue;

            bool hasCondition = edges.Any(e =>
                e.TargetNodeId == node.NodeId
                && e.TargetPort == LoopNodeNames.ExitConditionPort);

            if (!hasCondition)
                issues.Add(new ValidationIssue(
                    "loop-exit-condition",
                    node.NodeId,
                    $"loop exit '{Label(node)}' has no source on its condition port, so the loop stalls on its last pass and the run ends completed with nothing explaining why",
                    "Wire a condition source into the exit's condition port."));
        }

        return issues;
    }

    /// <summary>Checks that every loop block is closed by exactly one exit, and that each back-edge pairs a reachable entry and exit.</summary>
    /// <remarks>
    /// Two exits back-edging into one entry is a shape error: the back-edge defines the block, and one block cannot
    /// have two closing braces. A back-edge whose exit is not reachable from its entry closes nothing, because the
    /// exit sits outside the loop it claims to close.
    /// The check reads the blocks the block computation accepted, so every back-edge it reports is one that
    /// produced no block.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="topologies">The graph's loop blocks and back-edges.</param>
    /// <returns>One issue per mispaired back-edge, or an empty list when every back-edge pairs cleanly.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckLoopExitPairing(
        IReadOnlyList<GraphNode> nodes,
        LoopBlockStructure.GraphLoopTopologies topologies)
    {
        IReadOnlyList<GraphEdge> backEdges = topologies.BackEdges;

        HashSet<(string EntryNodeId, string ExitNodeId)> paired =
            [.. topologies.Blocks.Select(b => (b.EntryNodeId, b.ExitNodeId))];

        Dictionary<string, string> labelsByNodeId = BuildLabels(nodes);

        List<ValidationIssue> issues = [];

        foreach (GraphEdge edge in backEdges)
        {
            if (paired.Contains((edge.TargetNodeId, edge.SourceNodeId)))
                continue;

            int exitsOnEntry = backEdges.Count(e => e.TargetNodeId == edge.TargetNodeId);
            string problem = exitsOnEntry > 1
                ? $"loop entry '{LabelFor(edge.TargetNodeId, labelsByNodeId)}' is closed by {exitsOnEntry} back-edges, but one loop block has exactly one exit"
                : $"loop exit '{LabelFor(edge.SourceNodeId, labelsByNodeId)}' is not reachable from loop entry '{LabelFor(edge.TargetNodeId, labelsByNodeId)}', so the back-edge closes no loop";

            issues.Add(new ValidationIssue(
                "loop-exit-pairing",
                EdgeKey.Of(edge),
                problem,
                "Rewire the back-edge so one exit closes one entry, and the exit sits inside the loop."));
        }

        return issues;
    }

    /// <summary>Checks that every input port of every node inside a loop block is fed only by sources that re-fire.</summary>
    /// <remarks>
    /// A node inside a loop runs once per pass, so every value it reads must be delivered again on each pass. A
    /// port fed by a source that delivers once is delivered once, consumed on the first pass, and never receives
    /// again: the node stops firing, or keeps firing on inputs that are no longer current.
    /// A source re-fires when it is the block's loop entry - the back-edge drives it every pass - or when the
    /// runtime seeds it, or when every source feeding it in turn re-fires. That last clause is what makes this a
    /// walk rather than a test of one node: a node fed by another node that cannot re-fire cannot re-fire either.
    /// Membership of the block is deliberately not evidence of re-firing. A node can sit inside the block and still
    /// be fed only from outside it, and treating membership as proof is what hid this defect.
    /// The exit's condition port is the worst case, and its issue text says so: the loop stalls rather than running
    /// forever, and the run ends completed with nothing in the stream explaining why.
    /// A node whose type is not registered belongs to the registration check, so it is skipped here.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="topologies">The graph's loop blocks and back-edges.</param>
    /// <param name="nodeLookup">The lookup the node types' declared defaults resolve against.</param>
    /// <returns>One issue per starving port, or an empty list when every in-loop port re-fires.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckLoopInputStarvation(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        LoopBlockStructure.GraphLoopTopologies topologies,
        INodeDescriptorLookup nodeLookup)
    {
        IReadOnlyList<LoopBlockStructure.LoopBlock> blocks = topologies.Blocks;

        if (blocks.Count == 0)
            return [];

        Dictionary<string, string> labelsByNodeId = BuildLabels(nodes);
        Dictionary<string, GraphNode> nodesById = nodes.ToDictionary(node => node.NodeId);
        Dictionary<string, List<GraphEdge>> edgesByTarget = SeedSourceChecks.IndexEdgesByTarget(edges);

        HashSet<string> refiringNodeIds = ComputeRefiringNodeIds(
            nodes, nodeDescriptorsByNodeId, nodeLookup, edgesByTarget, blocks);

        List<ValidationIssue> issues = [];

        foreach (LoopBlockStructure.LoopBlock block in blocks)
        {
            foreach (GraphNode node in nodes)
            {
                if (!block.MemberNodeIds.Contains(node.NodeId))
                    continue;

                // A node that re-fires needs no report. A non-root in the set has every source in the set, so its
                // ports pass the check anyway; a root has sources that never deliver again - the loop entry is fed
                // by the chain before the loop - and reporting those would be wrong, because the root's own
                // delivery is what the loop relies on.
                if (refiringNodeIds.Contains(node.NodeId))
                    continue;

                if (nodeDescriptorsByNodeId.GetValueOrDefault(node.NodeId) is not { } descriptor)
                    continue;

                foreach (PortDescriptor port in descriptor.InputPorts)
                {
                    ValidationIssue? issue = CheckPortStarvation(
                        node, port, edgesByTarget, refiringNodeIds, nodesById, nodeDescriptorsByNodeId, nodeLookup, labelsByNodeId);

                    if (issue is not null)
                        issues.Add(issue);
                }
            }
        }

        return issues;
    }

    /// <summary>Computes the nodes that can deliver again on a later pass.</summary>
    /// <remarks>
    /// The set starts from the roots: every block's loop entry, which the back-edge drives every pass, and every
    /// node the runtime seeds, which starts at run start and whose delivery stays readable. It then grows to hold
    /// any node whose every connected source is already in it, and repeats until nothing new joins.
    /// The repetition is what makes the answer honest. A single pass over the graph would mark a node as re-firing
    /// because its source sits inside the block, without asking whether that source can re-fire itself, and would
    /// move the wrong assumption one hop downstream instead of removing it.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="nodeLookup">The lookup the node types' declared defaults resolve against.</param>
    /// <param name="edgesByTarget">The graph's edges indexed by target node id.</param>
    /// <param name="blocks">The graph's loop blocks.</param>
    /// <returns>The ids of every node that can deliver again on a later pass. Never null.</returns>
    private static HashSet<string> ComputeRefiringNodeIds(
        IReadOnlyList<GraphNode> nodes,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        INodeDescriptorLookup nodeLookup,
        Dictionary<string, List<GraphEdge>> edgesByTarget,
        IReadOnlyList<LoopBlockStructure.LoopBlock> blocks)
    {
        HashSet<string> refiringNodeIds = [];

        foreach (LoopBlockStructure.LoopBlock block in blocks)
            refiringNodeIds.Add(block.EntryNodeId);

        foreach (GraphNode node in nodes)
        {
            NodeDescriptor? descriptor = nodeDescriptorsByNodeId.GetValueOrDefault(node.NodeId);
            if (SeedEligibility.IsSeedEligible(node, edgesByTarget, descriptor, nodeLookup))
                refiringNodeIds.Add(node.NodeId);
        }

        bool grew = true;
        while (grew)
        {
            grew = false;

            foreach (GraphNode node in nodes)
            {
                if (refiringNodeIds.Contains(node.NodeId))
                    continue;

                IReadOnlyList<GraphEdge> incoming = SeedSourceChecks.EdgesInto(edgesByTarget, node.NodeId);
                if (incoming.Count == 0)
                    continue;

                if (incoming.Any(edge => !refiringNodeIds.Contains(edge.SourceNodeId)))
                    continue;

                refiringNodeIds.Add(node.NodeId);
                grew = true;
            }
        }

        return refiringNodeIds;
    }

    /// <summary>Runs every loop check and returns every issue found.</summary>
    /// <remarks>
    /// Full validation reports every defect, so the aggregate concatenates the checks' outputs. The loop blocks and
    /// back-edges arrive already computed, so the back-edge detection and the block computation run once per
    /// validation instead of once per check.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="topologies">The graph's loop blocks and back-edges, from <see cref="LoopBlockStructure.GraphLoopTopologies.Compute"/>.</param>
    /// <param name="nodeLookup">The lookup the node types' declared defaults resolve against.</param>
    /// <returns>Every issue every loop check found, in check order. Empty when the graph's loops are sound.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckAllLoopChecks(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        LoopBlockStructure.GraphLoopTopologies topologies,
        INodeDescriptorLookup nodeLookup)
    {
        List<ValidationIssue> issues = [];

        issues.AddRange(CheckIllegalCycle(nodes, edges, topologies));
        issues.AddRange(CheckLoopEntrySource(nodes, edges, topologies));
        issues.AddRange(CheckLoopExitCondition(nodes, edges));
        issues.AddRange(CheckLoopExitPairing(nodes, topologies));
        issues.AddRange(CheckLoopInputStarvation(nodes, edges, nodeDescriptorsByNodeId, topologies, nodeLookup));

        return issues;
    }

    /// <summary>Checks one input port of one in-loop node for starvation.</summary>
    /// <remarks>
    /// A source whose node the graph does not carry belongs to the endpoint existence check, so it is skipped.
    /// The port starves when any connected source cannot re-fire, whatever the port's convergence: under And the
    /// port waits for a source that never delivers again, and under Or the port keeps firing on whichever source
    /// does, which leaves the node reading a value that is no longer current.
    /// </remarks>
    /// <param name="node">The in-loop node the port belongs to.</param>
    /// <param name="port">The input port to check.</param>
    /// <param name="edgesByTarget">The graph's edges indexed by target node id.</param>
    /// <param name="refiringNodeIds">The ids of every node that can deliver again on a later pass.</param>
    /// <param name="nodesById">The graph's nodes indexed by node id.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="nodeLookup">The lookup the node types' declared defaults resolve against.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>The issue for the port, or null when every source on the port re-fires.</returns>
    private static ValidationIssue? CheckPortStarvation(
        GraphNode node,
        PortDescriptor port,
        Dictionary<string, List<GraphEdge>> edgesByTarget,
        HashSet<string> refiringNodeIds,
        Dictionary<string, GraphNode> nodesById,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        INodeDescriptorLookup nodeLookup,
        Dictionary<string, string> labelsByNodeId)
    {
        List<GraphEdge> starvingEdges = [];

        foreach (GraphEdge edge in SeedSourceChecks.EdgesInto(edgesByTarget, node.NodeId))
        {
            if (edge.TargetPort != port.Name)
                continue;

            if (!nodesById.ContainsKey(edge.SourceNodeId))
                continue;

            if (!refiringNodeIds.Contains(edge.SourceNodeId))
                starvingEdges.Add(edge);
        }

        if (starvingEdges.Count == 0)
            return null;

        bool isExitCondition = node.NodeType == LoopNodeNames.ExitType
            && port.Name == LoopNodeNames.ExitConditionPort;

        return new ValidationIssue(
            "loop-input-starvation",
            EdgeKey.Of(starvingEdges[0]),
            BuildStarvationProblem(
                node, port, starvingEdges, isExitCondition,
                nodesById, nodeDescriptorsByNodeId, nodeLookup, labelsByNodeId),
            "Feed the port from a source that fires every pass: a node inside the loop, the loop entry, or a node the runtime seeds.");
    }

    /// <summary>Writes the problem statement for a starving port.</summary>
    /// <remarks>
    /// A source can fail to re-fire for two reasons the author fixes differently: it sits outside the loop and
    /// fires once, or it cannot start at all because a required input of its own carries no value. The statement
    /// names the reason so the resolution matches it.
    /// </remarks>
    /// <param name="node">The in-loop node the port belongs to.</param>
    /// <param name="port">The starving input port.</param>
    /// <param name="starvingEdges">The edges from sources that cannot deliver again.</param>
    /// <param name="isExitCondition">Whether the port is a loop exit's condition port.</param>
    /// <param name="nodesById">The graph's nodes indexed by node id.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="nodeLookup">The lookup the node types' declared defaults resolve against.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>The problem statement. Never null.</returns>
    private static string BuildStarvationProblem(
        GraphNode node,
        PortDescriptor port,
        IReadOnlyList<GraphEdge> starvingEdges,
        bool isExitCondition,
        Dictionary<string, GraphNode> nodesById,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        INodeDescriptorLookup nodeLookup,
        Dictionary<string, string> labelsByNodeId)
    {
        string sourceLabels = string.Join(
            ", ",
            starvingEdges.Select(edge => $"'{LabelFor(edge.SourceNodeId, labelsByNodeId)}'"));

        if (isExitCondition)
            return $"loop exit '{Label(node)}' has its condition fed by {sourceLabels}, which cannot deliver again on a later pass, so the loop stalls on its last pass - the run ends completed with nothing in the stream explaining why";

        string unsatisfiable = DescribeUnsatisfiableSource(starvingEdges, nodesById, nodeDescriptorsByNodeId, nodeLookup);
        if (unsatisfiable.Length > 0)
            return $"node '{Label(node)}' has input port '{port.Name}' fed by {sourceLabels}, which cannot deliver again on a later pass because {unsatisfiable}";

        return $"node '{Label(node)}' has input port '{port.Name}' fed by {sourceLabels}, which cannot deliver again on a later pass, so the port is delivered once, consumed on the first pass, and never receives again";
    }

    /// <summary>Describes a starving source that cannot start for want of an input value.</summary>
    /// <remarks>
    /// A node the runtime never seeds is never started, so it delivers nothing at all. When the reason is a
    /// required port with no value, that port is what the author has to fix, and naming it is the difference
    /// between an actionable issue and one that only says "outside the loop".
    /// </remarks>
    /// <param name="starvingEdges">The edges from sources that cannot deliver again.</param>
    /// <param name="nodesById">The graph's nodes indexed by node id.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="nodeLookup">The lookup the node types' declared defaults resolve against.</param>
    /// <returns>The reason, or an empty string when no source is unsatisfiable.</returns>
    private static string DescribeUnsatisfiableSource(
        IReadOnlyList<GraphEdge> starvingEdges,
        Dictionary<string, GraphNode> nodesById,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        INodeDescriptorLookup nodeLookup)
    {
        foreach (GraphEdge edge in starvingEdges)
        {
            if (!nodesById.TryGetValue(edge.SourceNodeId, out GraphNode? sourceNode))
                continue;

            NodeDescriptor? descriptor = nodeDescriptorsByNodeId.GetValueOrDefault(edge.SourceNodeId);
            if (descriptor is null)
                continue;

            if (SeedEligibility.FindUnsatisfiedRequiredPort(sourceNode, descriptor, nodeLookup) is not { } missingPort)
                continue;

            return $"its input port '{missingPort.Name}' carries no value and no edge, so it is never started - give that port a default on the node";
        }

        return string.Empty;
    }

    /// <summary>Builds the display label of every node in the graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <returns>The display label per node id. Empty when the graph carries no nodes.</returns>
    private static Dictionary<string, string> BuildLabels(IReadOnlyList<GraphNode> nodes) =>
        NodeLabel.Build(nodes);

    /// <summary>Names a node the way the author sees it on the canvas.</summary>
    /// <param name="node">The node to name.</param>
    /// <returns>The node's display name and short id. Never null.</returns>
    private static string Label(GraphNode node) => NodeLabel.Of(node);

    /// <summary>Names a node from its id alone.</summary>
    /// <param name="nodeId">Id of the node to name.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>The node's label, or its short id when the graph does not carry the node. Never null.</returns>
    private static string LabelFor(string nodeId, Dictionary<string, string> labelsByNodeId) =>
        NodeLabel.For(nodeId, labelsByNodeId);

    /// <summary>Walks the graph depth-first and reports the first edge that closes a cycle.</summary>
    /// <param name="startNodeId">The node to walk from.</param>
    /// <param name="edgesBySource">The graph's edges with the back-edges removed, indexed by source node id.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <param name="visited">Every node already visited by the outer walk.</param>
    /// <param name="onStack">The nodes on the current depth-first path.</param>
    /// <returns>The issue for the first closing edge found, or null when the walk finds none.</returns>
    private static ValidationIssue? FindCycleFrom(
        string startNodeId,
        Dictionary<string, List<GraphEdge>> edgesBySource,
        Dictionary<string, string> labelsByNodeId,
        HashSet<string> visited,
        HashSet<string> onStack)
    {
        visited.Add(startNodeId);
        onStack.Add(startNodeId);

        if (edgesBySource.TryGetValue(startNodeId, out List<GraphEdge>? outEdges))
        {
            foreach (GraphEdge edge in outEdges)
            {
                if (onStack.Contains(edge.TargetNodeId))
                    return new ValidationIssue(
                        "loop-cycle",
                        EdgeKey.Of(edge),
                        $"edge from '{LabelFor(edge.SourceNodeId, labelsByNodeId)}' to '{LabelFor(edge.TargetNodeId, labelsByNodeId)}' closes a cycle outside a loop back-edge",
                        "Remove the edge or route it through a loop exit's back-edge.");

                if (!visited.Contains(edge.TargetNodeId))
                {
                    ValidationIssue? nested = FindCycleFrom(edge.TargetNodeId, edgesBySource, labelsByNodeId, visited, onStack);
                    if (nested is not null)
                        return nested;
                }
            }
        }

        onStack.Remove(startNodeId);
        return null;
    }
}
