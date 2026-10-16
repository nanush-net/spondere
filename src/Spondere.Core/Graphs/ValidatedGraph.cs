namespace Spondere.Core.Graphs;

/// <summary>A graph that validation has accepted.</summary>
/// <remarks>
/// The engine's gate type. Only the graph validator can construct one, and the runtime accepts this type
/// only, so no code path starts a run from an unvalidated graph.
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

    internal ValidatedGraph(ArchetypeGraph archetypeGraph)
    {
        ArchetypeGraph = archetypeGraph;
    }
}
