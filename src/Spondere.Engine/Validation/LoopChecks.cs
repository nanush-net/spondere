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

    /// <summary>Checks that every input port of every node inside a loop block re-fires on every pass.</summary>
    /// <remarks>
    /// A port starves when nothing that feeds it can deliver again after the first pass. A source re-fires when it
    /// sits inside the block, is a seeded source, or is an in-loop variable reader. A seeded source has no incoming
    /// edges and is not a trigger, and its delivery is sticky, so downstream reads survive the pass's consumption.
    /// A trigger fires once per invocation, so a trigger-fed in-loop port starves like any other outside source.
    /// Whether an outside source starves the port depends on the port's convergence. Under And the port waits for
    /// every connected source, so one outside source that never delivers again stalls the port for good. Under Or
    /// the port fires on any delivery, so one source that re-fires keeps it alive and the outside source is
    /// harmless - which is why a loop entry's input port, fed by both the pre-loop chain and the back-edge, is not
    /// reported.
    /// The exit's condition port is the worst case, and its issue text says so: the loop stalls rather than running
    /// forever, and the run ends completed with nothing in the stream explaining why.
    /// A node whose type is not registered belongs to the registration check, so it is skipped here.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="topologies">The graph's loop blocks and back-edges.</param>
    /// <returns>One issue per starving port, or an empty list when every in-loop port re-fires.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckLoopInputStarvation(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        LoopBlockStructure.GraphLoopTopologies topologies)
    {
        IReadOnlyList<LoopBlockStructure.LoopBlock> blocks = topologies.Blocks;

        if (blocks.Count == 0)
            return [];

        Dictionary<string, string> labelsByNodeId = BuildLabels(nodes);
        HashSet<string> nodesWithIncomingEdges = [.. edges.Select(e => e.TargetNodeId)];

        List<ValidationIssue> issues = [];

        foreach (LoopBlockStructure.LoopBlock block in blocks)
        {
            foreach (GraphNode node in nodes)
            {
                if (!block.MemberNodeIds.Contains(node.NodeId))
                    continue;

                if (nodeDescriptorsByNodeId.GetValueOrDefault(node.NodeId) is not { } descriptor)
                    continue;

                foreach (PortDescriptor port in descriptor.InputPorts)
                {
                    ValidationIssue? issue = CheckPortStarvation(
                        node, port, block, edges, nodeDescriptorsByNodeId, nodesWithIncomingEdges, labelsByNodeId);

                    if (issue is not null)
                        issues.Add(issue);
                }
            }
        }

        return issues;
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
    /// <returns>Every issue every loop check found, in check order. Empty when the graph's loops are sound.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckAllLoopChecks(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        LoopBlockStructure.GraphLoopTopologies topologies)
    {
        List<ValidationIssue> issues = [];

        issues.AddRange(CheckIllegalCycle(nodes, edges, topologies));
        issues.AddRange(CheckLoopEntrySource(nodes, edges, topologies));
        issues.AddRange(CheckLoopExitCondition(nodes, edges));
        issues.AddRange(CheckLoopExitPairing(nodes, topologies));
        issues.AddRange(CheckLoopInputStarvation(nodes, edges, nodeDescriptorsByNodeId, topologies));

        return issues;
    }

    /// <summary>Checks one input port of one in-loop node for starvation.</summary>
    /// <remarks>
    /// The port's sources split in two: those that can deliver again on a later pass, and those that cannot. A
    /// source whose node the graph does not carry belongs to the endpoint existence check and is skipped.
    /// Under Or the port needs one source that delivers again. Under And it needs every source to, so each source
    /// that cannot is a defect.
    /// </remarks>
    /// <param name="node">The in-loop node the port belongs to.</param>
    /// <param name="port">The input port to check.</param>
    /// <param name="block">The loop block the node sits in.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="nodesWithIncomingEdges">The ids of every node that has an incoming edge.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>The issue for the port, or null when the port re-fires every pass.</returns>
    private static ValidationIssue? CheckPortStarvation(
        GraphNode node,
        PortDescriptor port,
        LoopBlockStructure.LoopBlock block,
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        HashSet<string> nodesWithIncomingEdges,
        Dictionary<string, string> labelsByNodeId)
    {
        List<GraphEdge> starvingEdges = [];
        bool hasRefiringSource = false;

        foreach (GraphEdge edge in edges)
        {
            if (edge.TargetNodeId != node.NodeId || edge.TargetPort != port.Name)
                continue;

            if (block.MemberNodeIds.Contains(edge.SourceNodeId))
            {
                hasRefiringSource = true;
                continue;
            }

            NodeDescriptor? sourceDescriptor = nodeDescriptorsByNodeId.GetValueOrDefault(edge.SourceNodeId);
            if (sourceDescriptor is null)
                continue;

            if (IsSeededSource(edge.SourceNodeId, sourceDescriptor, nodesWithIncomingEdges))
            {
                hasRefiringSource = true;
                continue;
            }

            starvingEdges.Add(edge);
        }

        if (starvingEdges.Count == 0)
            return null;

        if (port.Convergence == ConvergenceSemantics.Or && hasRefiringSource)
            return null;

        bool isExitCondition = node.NodeType == LoopNodeNames.ExitType
            && port.Name == LoopNodeNames.ExitConditionPort;

        return new ValidationIssue(
            "loop-input-starvation",
            EdgeKey.Of(starvingEdges[0]),
            BuildStarvationProblem(node, port, starvingEdges, hasRefiringSource, isExitCondition, labelsByNodeId),
            "Feed the port from inside the loop, from a seeded source, or through an in-loop variable reader.");
    }

    /// <summary>Writes the problem statement for a starving port.</summary>
    /// <param name="node">The in-loop node the port belongs to.</param>
    /// <param name="port">The starving input port.</param>
    /// <param name="starvingEdges">The edges from sources that cannot deliver again.</param>
    /// <param name="hasRefiringSource">Whether any source can deliver again on a later pass.</param>
    /// <param name="isExitCondition">Whether the port is a loop exit's condition port.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>The problem statement. Never null.</returns>
    private static string BuildStarvationProblem(
        GraphNode node,
        PortDescriptor port,
        IReadOnlyList<GraphEdge> starvingEdges,
        bool hasRefiringSource,
        bool isExitCondition,
        Dictionary<string, string> labelsByNodeId)
    {
        string sourceLabels = string.Join(
            ", ",
            starvingEdges.Select(edge => $"'{LabelFor(edge.SourceNodeId, labelsByNodeId)}'"));

        if (isExitCondition)
            return $"loop exit '{Label(node)}' has its condition fed only from outside the loop by {sourceLabels}, so the condition is delivered once, consumed on the first pass, and the loop stalls on its last pass - the run ends completed with nothing in the stream explaining why";

        if (hasRefiringSource)
            return $"node '{Label(node)}' has input port '{port.Name}' converging on every source, and {sourceLabels} feeds it from outside the loop, so that source never delivers to the port again after the first pass and the node never fires again";

        return $"node '{Label(node)}' has input port '{port.Name}' fed only from outside the loop by {sourceLabels}, so the port is delivered once, consumed on the first pass, and never receives again - the node never fires again and the walk ends early";
    }

    /// <summary>Reports whether a node is a seeded source.</summary>
    /// <remarks>A seeded source has no incoming edges and is not a trigger, so the runtime starts it at run start and its delivery stays readable across passes.</remarks>
    /// <param name="nodeId">Id of the source node.</param>
    /// <param name="descriptor">The source node's descriptor.</param>
    /// <param name="nodesWithIncomingEdges">The ids of every node that has an incoming edge.</param>
    /// <returns>True when the node is a seeded source; false otherwise.</returns>
    private static bool IsSeededSource(
        string nodeId,
        NodeDescriptor descriptor,
        HashSet<string> nodesWithIncomingEdges) =>
        !nodesWithIncomingEdges.Contains(nodeId) && !descriptor.IsTrigger;

    /// <summary>Builds the display label of every node in the graph.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <returns>The display label per node id. Empty when the graph carries no nodes.</returns>
    private static Dictionary<string, string> BuildLabels(IReadOnlyList<GraphNode> nodes)
    {
        Dictionary<string, string> labelsByNodeId = [];
        foreach (GraphNode node in nodes)
            labelsByNodeId[node.NodeId] = Label(node);

        return labelsByNodeId;
    }

    /// <summary>Names a node the way the author sees it on the canvas.</summary>
    /// <remarks>
    /// The display name falls back to the node type, because a node the author never renamed carries no display
    /// name. The last four characters of the id follow in parentheses, so two nodes sharing a type stay
    /// distinguishable in a message.
    /// </remarks>
    /// <param name="node">The node to name.</param>
    /// <returns>The node's display name and short id. Never null.</returns>
    private static string Label(GraphNode node) =>
        $"{node.DisplayName ?? node.NodeType} ({ShortId(node.NodeId)})";

    /// <summary>Names a node from its id alone.</summary>
    /// <param name="nodeId">Id of the node to name.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>The node's label, or its short id when the graph does not carry the node. Never null.</returns>
    private static string LabelFor(string nodeId, Dictionary<string, string> labelsByNodeId) =>
        labelsByNodeId.GetValueOrDefault(nodeId) ?? ShortId(nodeId);

    /// <summary>Takes the last four characters of a node id.</summary>
    /// <param name="nodeId">The node id to shorten.</param>
    /// <returns>The last four characters, or the whole id when it is shorter. Never null.</returns>
    private static string ShortId(string nodeId) =>
        nodeId.Length <= 4 ? nodeId : nodeId[^4..];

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
