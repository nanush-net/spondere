using Spondere.Abstractions.Nodes;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Computes a graph's loop structure from its back-edges.</summary>
/// <remarks>
/// A back-edge is an edge from a LoopExit's <c>loop</c> output port to a LoopEntry's <c>input</c> port. A loop
/// block is the entry, the exit, and every node the walk from the entry to the exit finds in either direction.
/// This is the only place that works out loop structure. The loop checks read it, and the validated graph
/// carries its result to the runtime, which never infers loops itself.
/// The node and port names it matches on come from <see cref="LoopNodeNames"/>, the one table the loop nodes and
/// the loop checks both read, so the node side and the check side cannot disagree about a name.
/// </remarks>
internal static class LoopBlockStructure
{
    /// <summary>One loop block: the paired entry, the exit, and the member node ids.</summary>
    internal sealed record LoopBlock
    {
        /// <summary>The block's loop entry node id.</summary>
        public string EntryNodeId { get; }

        /// <summary>The block's loop exit node id.</summary>
        public string ExitNodeId { get; }

        /// <summary>The ids of every node inside the block, entry and exit included.</summary>
        public IReadOnlySet<string> MemberNodeIds { get; }

        internal LoopBlock(string entryNodeId, string exitNodeId, IReadOnlySet<string> memberNodeIds)
        {
            EntryNodeId = entryNodeId;
            ExitNodeId = exitNodeId;
            MemberNodeIds = memberNodeIds;
        }
    }

    /// <summary>Every loop a graph contains: its back-edges and the blocks those back-edges define.</summary>
    /// <remarks>
    /// The two are one computation because each block is derived from a back-edge, so a caller holding one
    /// without the other would work it out again. Full validation computes this once and shares it with every
    /// loop check and with the validated graph's loop membership.
    /// </remarks>
    internal sealed record GraphLoopTopologies
    {
        /// <summary>The graph's back-edges, in edge order.</summary>
        public IReadOnlyList<GraphEdge> BackEdges { get; }

        /// <summary>Every well-formed loop block in the graph.</summary>
        /// <value>
        /// A flat list with one block per well-formed entry and exit pair. Nested loops appear as separate
        /// blocks, and an inner block's members are a subset of the outer block's.
        /// The list does not line up with <see cref="BackEdges"/>: a mispaired back-edge defines no block, so a
        /// block is found from an edge by the entry and exit ids it carries, never by position. Empty when the
        /// graph has no loops.
        /// </value>
        public IReadOnlyList<LoopBlock> Blocks { get; }

        private GraphLoopTopologies(IReadOnlyList<GraphEdge> backEdges, IReadOnlyList<LoopBlock> blocks)
        {
            BackEdges = backEdges;
            Blocks = blocks;
        }

        /// <summary>Computes every loop a graph contains.</summary>
        /// <param name="nodes">The graph's nodes.</param>
        /// <param name="edges">The graph's edges.</param>
        /// <returns>The graph's loop blocks and the back-edges that define them. Never null.</returns>
        internal static GraphLoopTopologies ComputeLoopTopologies(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges)
        {
            List<GraphEdge> backEdges = FindBackEdges(nodes, edges);
            return new GraphLoopTopologies(backEdges, ComputeLoopBlocks(edges, backEdges));
        }
    }

    /// <summary>Finds every back-edge in the graph.</summary>
    /// <remarks>
    /// Every edge with the back-edge shape is reported, whether or not the loop it closes is legal - the shape
    /// checks own legality. An edge whose endpoint the graph does not carry has no type to match, so it is not a
    /// back-edge and belongs to the endpoint existence check.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <returns>The back-edges, in edge order. Empty when the graph has none.</returns>
    internal static List<GraphEdge> FindBackEdges(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges)
    {
        Dictionary<string, string> nodeTypeByNodeId = IndexNodeTypes(nodes);

        List<GraphEdge> backEdges = [];
        foreach (GraphEdge edge in edges)
        {
            if (IsBackEdge(edge, nodeTypeByNodeId))
                backEdges.Add(edge);
        }

        return backEdges;
    }

    /// <summary>Reads each node's type into a lookup keyed by node id.</summary>
    /// <remarks>Built once so the edge sweep tests a dictionary instead of searching the node list for every edge.</remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <returns>The node type per node id. Empty when the graph carries no nodes.</returns>
    private static Dictionary<string, string> IndexNodeTypes(IReadOnlyList<GraphNode> nodes)
    {
        Dictionary<string, string> nodeTypeByNodeId = [];
        foreach (GraphNode node in nodes)
            nodeTypeByNodeId[node.NodeId] = node.NodeType;

        return nodeTypeByNodeId;
    }

    /// <summary>Reports whether an edge runs from a loop exit's back-edge port to a loop entry's input port.</summary>
    /// <remarks>Both ends of the edge must match. An edge that matches one end only is an ordinary edge.</remarks>
    /// <param name="edge">The edge to test.</param>
    /// <param name="nodeTypeByNodeId">The node type per node id.</param>
    /// <returns>True when the edge is a back-edge; false otherwise.</returns>
    private static bool IsBackEdge(GraphEdge edge, Dictionary<string, string> nodeTypeByNodeId)
    {
        bool sourceIsExitLoopOutput = nodeTypeByNodeId.GetValueOrDefault(edge.SourceNodeId) == LoopNodeNames.ExitType
            && edge.SourcePort == LoopNodeNames.ExitLoopPort;

        bool targetIsEntryInput = nodeTypeByNodeId.GetValueOrDefault(edge.TargetNodeId) == LoopNodeNames.EntryType
            && edge.TargetPort == LoopNodeNames.EntryInputPort;

        return sourceIsExitLoopOutput && targetIsEntryInput;
    }

    /// <summary>Computes the loop blocks the graph's back-edges define.</summary>
    /// <remarks>
    /// A back-edge names its entry and its exit, so the pairing needs no separate data. A block's members are what
    /// the two bounded walks find, unioned, plus both endpoints. Nesting needs no special handling: an inner
    /// block's members are a subset of the outer block's.
    /// A pair defines no block in three cases - two back-edges arriving at one entry, two leaving one exit, or an
    /// exit that cannot be reached from its entry. The loop exit pairing check reports each of those shapes, so
    /// none of them is dropped silently.
    /// </remarks>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="backEdges">The graph's back-edges, from <see cref="FindBackEdges"/>.</param>
    /// <returns>The well-formed loop blocks. Empty when the graph has none.</returns>
    internal static IReadOnlyList<LoopBlock> ComputeLoopBlocks(
        IReadOnlyList<GraphEdge> edges,
        IReadOnlyList<GraphEdge> backEdges)
    {
        HashSet<(string EntryNodeId, string ExitNodeId)> pairs = PairBackEdges(backEdges);

        (Dictionary<string, int> pairCountByEntry, Dictionary<string, int> pairCountByExit) =
            CountPairsByEndpoint(pairs);

        (Dictionary<string, List<string>> successorsByNodeId, Dictionary<string, List<string>> predecessorsByNodeId) =
            IndexNeighbors(edges);

        List<LoopBlock> blocks = [];
        foreach ((string entryNodeId, string exitNodeId) in pairs)
        {
            LoopBlock? block = TryComputeBlock(
                entryNodeId, exitNodeId, pairCountByEntry, pairCountByExit, successorsByNodeId, predecessorsByNodeId);

            if (block is not null)
                blocks.Add(block);
        }

        return blocks;
    }

    /// <summary>Keys the graph's back-edges the way a validation issue keys an edge.</summary>
    /// <remarks>
    /// A surface marks the back-edge so the loop reads as a loop, and it can only do that if it knows which
    /// edges close one. The keys travel on the validated graph rather than being worked out again by whoever
    /// renders the graph.
    /// </remarks>
    /// <param name="backEdges">The graph's back-edges, from <see cref="FindBackEdges"/>.</param>
    /// <returns>One key per back-edge, in edge order. Empty when the graph has none.</returns>
    internal static IReadOnlyList<string> ComputeBackEdgeKeys(IReadOnlyList<GraphEdge> backEdges) =>
        backEdges.Select(EdgeKey.Of).ToList();

    /// <summary>Computes the loop entries enclosing each node.</summary>
    /// <remarks>
    /// This answers "which loops does this node sit inside?". A node outside every loop has no entry, and a loop's
    /// entry node sits inside its own loop, so it carries its own id. The entries are ordered outermost first, so
    /// the innermost loop is the last one.
    /// The order comes from block size. Two blocks that share a node always nest: the shared node reaches both
    /// exits, and each exit's back-edge puts the other entry inside the first block, which makes one block a
    /// subset of the other. Blocks that share nothing never appear in one node's list. A node's blocks are
    /// therefore strictly nested, their member counts always differ, and ordering by count descending puts the
    /// outermost first.
    /// </remarks>
    /// <param name="blocks">The graph's well-formed loop blocks, from <see cref="ComputeLoopBlocks"/>.</param>
    /// <returns>The enclosing loop entry ids per node id, outermost first. Empty when the graph has no loops.</returns>
    internal static IReadOnlyDictionary<string, IReadOnlyList<string>> ComputeEnclosingLoopEntryIds(
        IReadOnlyList<LoopBlock> blocks)
    {
        Dictionary<string, List<LoopBlock>> blocksByNodeId = [];
        foreach (LoopBlock block in blocks)
        {
            foreach (string memberNodeId in block.MemberNodeIds)
            {
                if (!blocksByNodeId.TryGetValue(memberNodeId, out List<LoopBlock>? nodeBlocks))
                    blocksByNodeId[memberNodeId] = nodeBlocks = [];
                nodeBlocks.Add(block);
            }
        }

        Dictionary<string, IReadOnlyList<string>> entryIdsByNodeId = [];
        foreach ((string nodeId, List<LoopBlock> nodeBlocks) in blocksByNodeId)
        {
            entryIdsByNodeId[nodeId] = nodeBlocks
                .OrderByDescending(block => block.MemberNodeIds.Count)
                .Select(block => block.EntryNodeId)
                .ToList();
        }

        return entryIdsByNodeId;
    }

    /// <summary>Reduces the back-edges to the entry and exit pairs they name.</summary>
    /// <remarks>A set, because two edges between the same pair describe one block and cannot change its members.</remarks>
    /// <param name="backEdges">The graph's back-edges.</param>
    /// <returns>The entry and exit pairs. Empty when the graph has no back-edges.</returns>
    private static HashSet<(string EntryNodeId, string ExitNodeId)> PairBackEdges(
        IReadOnlyList<GraphEdge> backEdges)
    {
        HashSet<(string EntryNodeId, string ExitNodeId)> pairs = [];
        foreach (GraphEdge edge in backEdges)
            pairs.Add((edge.TargetNodeId, edge.SourceNodeId));

        return pairs;
    }

    /// <summary>Counts how many pairs each entry and each exit takes part in.</summary>
    /// <remarks>
    /// A count above one is one defect seen from either side: several exits closing one entry, or one exit
    /// closing several. The block computation skips both shapes so the pairing check reports them alone.
    /// </remarks>
    /// <param name="pairs">The entry and exit pairs.</param>
    /// <returns>The pair count per entry node id and the pair count per exit node id.</returns>
    private static (Dictionary<string, int> ByEntry, Dictionary<string, int> ByExit) CountPairsByEndpoint(
        HashSet<(string EntryNodeId, string ExitNodeId)> pairs)
    {
        Dictionary<string, int> pairCountByEntry = [];
        Dictionary<string, int> pairCountByExit = [];

        foreach ((string entryNodeId, string exitNodeId) in pairs)
        {
            pairCountByEntry[entryNodeId] = pairCountByEntry.GetValueOrDefault(entryNodeId) + 1;
            pairCountByExit[exitNodeId] = pairCountByExit.GetValueOrDefault(exitNodeId) + 1;
        }

        return (pairCountByEntry, pairCountByExit);
    }

    /// <summary>Indexes each node's neighbors in both edge directions.</summary>
    /// <remarks>
    /// Both directions are needed because the member computation walks forward from the entry and backward from
    /// the exit. Indexing once keeps each walk from scanning the whole edge list at every node it visits. The
    /// index holds node ids rather than edges, because a walk asks which node comes next and never which edge led
    /// there.
    /// </remarks>
    /// <param name="edges">The graph's edges.</param>
    /// <returns>The successor node ids per node id and the predecessor node ids per node id.</returns>
    private static (Dictionary<string, List<string>> Successors, Dictionary<string, List<string>> Predecessors) IndexNeighbors(
        IReadOnlyList<GraphEdge> edges)
    {
        Dictionary<string, List<string>> successorsByNodeId = [];
        Dictionary<string, List<string>> predecessorsByNodeId = [];

        foreach (GraphEdge edge in edges)
        {
            if (!successorsByNodeId.TryGetValue(edge.SourceNodeId, out List<string>? successors))
                successorsByNodeId[edge.SourceNodeId] = successors = [];
            successors.Add(edge.TargetNodeId);

            if (!predecessorsByNodeId.TryGetValue(edge.TargetNodeId, out List<string>? predecessors))
                predecessorsByNodeId[edge.TargetNodeId] = predecessors = [];
            predecessors.Add(edge.SourceNodeId);
        }

        return (successorsByNodeId, predecessorsByNodeId);
    }

    /// <summary>Computes one pair's loop block, or reports that the pair defines none.</summary>
    /// <remarks>
    /// A pair defines no block when its entry or its exit takes part in more than one pair, or when the exit is
    /// not reachable from the entry.
    /// Members are the nodes two walks find, unioned. The forward walk starts at the entry and stops at the exit:
    /// it reaches the exit but does not follow the exit's outputs, so the chain after the loop stays out. The
    /// backward walk starts at the exit and stops at the entry: it reaches the entry but does not follow the
    /// entry's inputs, so the chain before the loop stays out. The union is what catches a node that sits inside
    /// the loop without being on the path between the endpoints - a value source feeding the body, or a sink the
    /// exit feeds - which an intersection would drop because it is on one walk only.
    /// The union is a set, so a node both walks reach - the endpoints themselves, and anything on the path
    /// between them - is a member once.
    /// </remarks>
    /// <param name="entryNodeId">The pair's loop entry node id.</param>
    /// <param name="exitNodeId">The pair's loop exit node id.</param>
    /// <param name="pairCountByEntry">The pair count per entry node id.</param>
    /// <param name="pairCountByExit">The pair count per exit node id.</param>
    /// <param name="successorsByNodeId">The successor node ids per node id.</param>
    /// <param name="predecessorsByNodeId">The predecessor node ids per node id.</param>
    /// <returns>The pair's loop block, or null when the pair defines none.</returns>
    private static LoopBlock? TryComputeBlock(
        string entryNodeId,
        string exitNodeId,
        Dictionary<string, int> pairCountByEntry,
        Dictionary<string, int> pairCountByExit,
        Dictionary<string, List<string>> successorsByNodeId,
        Dictionary<string, List<string>> predecessorsByNodeId)
    {
        if (pairCountByEntry[entryNodeId] > 1 || pairCountByExit[exitNodeId] > 1)
            return null;

        HashSet<string> forwardFromEntry = CollectReachable(entryNodeId, successorsByNodeId);
        if (!forwardFromEntry.Contains(exitNodeId))
            return null;

        HashSet<string> forwardInsideBlock = CollectUntil(entryNodeId, exitNodeId, successorsByNodeId);
        HashSet<string> backwardInsideBlock = CollectUntil(exitNodeId, entryNodeId, predecessorsByNodeId);

        HashSet<string> memberNodeIds = [.. forwardInsideBlock, .. backwardInsideBlock, entryNodeId, exitNodeId];

        return new LoopBlock(entryNodeId, exitNodeId, memberNodeIds);
    }

    /// <summary>Collects every node reachable from a start node along one neighbor index.</summary>
    /// <remarks>
    /// The caller picks the direction by picking the index: successors walk forward and answer what the entry can
    /// reach, predecessors walk backward and answer what can reach the exit. The result always includes the start
    /// node.
    /// The walk follows every edge, back-edges included, and the visited set ends each cycle, so it needs no
    /// residual graph.
    /// </remarks>
    /// <param name="startNodeId">The node to start from.</param>
    /// <param name="neighborsByNodeId">The successor node ids per node id for a forward walk, or the predecessor node ids per node id for a backward walk.</param>
    /// <returns>The reachable node ids, including the start node. Never null.</returns>
    private static HashSet<string> CollectReachable(
        string startNodeId,
        Dictionary<string, List<string>> neighborsByNodeId)
    {
        HashSet<string> visited = [startNodeId];
        Queue<string> pending = new();
        pending.Enqueue(startNodeId);

        while (pending.Count > 0)
        {
            string current = pending.Dequeue();

            if (!neighborsByNodeId.TryGetValue(current, out List<string>? neighbors))
                continue;

            foreach (string neighbor in neighbors)
            {
                if (visited.Add(neighbor))
                    pending.Enqueue(neighbor);
            }
        }

        return visited;
    }

    /// <summary>Collects every node reachable from a start node along one neighbor index, without walking past a boundary.</summary>
    /// <remarks>
    /// The caller picks the direction by picking the index. The boundary is included in the result but is not
    /// expanded: its own neighbors belong to the other side of the loop. A forward walk from the entry bounded by
    /// the exit therefore holds the entry, everything on the way to the exit, and the exit, and stops before the
    /// exit's outputs. A backward walk from the exit bounded by the entry holds the same path and stops before the
    /// entry's inputs.
    /// The walk follows every edge and the visited set ends each cycle, so it needs no residual graph.
    /// </remarks>
    /// <param name="startNodeId">The node to start from.</param>
    /// <param name="boundaryNodeId">The node to include but not expand.</param>
    /// <param name="neighborsByNodeId">The successor node ids per node id for a forward walk, or the predecessor node ids per node id for a backward walk.</param>
    /// <returns>The reachable node ids including both endpoints. Never null.</returns>
    private static HashSet<string> CollectUntil(
        string startNodeId,
        string boundaryNodeId,
        Dictionary<string, List<string>> neighborsByNodeId)
    {
        HashSet<string> visited = [startNodeId];
        Queue<string> pending = new();
        pending.Enqueue(startNodeId);

        while (pending.Count > 0)
        {
            string current = pending.Dequeue();

            if (current == boundaryNodeId)
                continue;

            if (!neighborsByNodeId.TryGetValue(current, out List<string>? neighbors))
                continue;

            foreach (string neighbor in neighbors)
            {
                if (visited.Add(neighbor))
                    pending.Enqueue(neighbor);
            }
        }

        return visited;
    }
}
