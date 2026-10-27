namespace Spondere.Core.Graphs;

/// <summary>A graph that validation has accepted.</summary>
/// <remarks>
/// The engine's gate type. Only the graph validator can construct one, and the runtime accepts this type
/// only, so no code path starts a run from an unvalidated graph.
/// The loop membership and the back-edge keys the validator computed travel with the graph, so the runtime
/// reads which loops a node sits inside rather than inferring it, and a surface can name the back-edges without
/// working out loop structure of its own.
/// </remarks>
public sealed record ValidatedGraph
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
    internal IReadOnlyDictionary<string, IReadOnlyList<string>> LoopEntryIdsByNodeId { get; }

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
    internal ValidatedGraph(
        ArchetypeGraph archetypeGraph,
        IReadOnlyDictionary<string, IReadOnlyList<string>> loopEntryIdsByNodeId,
        IReadOnlyList<string> backEdgeKeys)
    {
        ArchetypeGraph = archetypeGraph;
        LoopEntryIdsByNodeId = loopEntryIdsByNodeId;
        BackEdgeKeys = backEdgeKeys;
    }
}
