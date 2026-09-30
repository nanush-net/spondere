namespace Spondere.Core.Graphs;

// The engine's gate type. Wraps ArchetypeGraph - only GraphValidator can
// construct one (internal ctor, InternalsVisibleTo from Core to Engine).
// GraphRuntime accepts only ValidatedGraph; no code path constructs a
// runtime from raw ArchetypeGraph. (D-GE-047, D-GE-059)
public sealed record ValidatedGraph
{
    public ArchetypeGraph ArchetypeGraph { get; }

    // Delegating properties - callers that read Nodes/Edges/GraphHash
    // don't change.
    public IReadOnlyList<GraphNode> Nodes => ArchetypeGraph.Nodes;

    public IReadOnlyList<GraphEdge> Edges => ArchetypeGraph.Edges;

    public string GraphHash => ArchetypeGraph.GraphHash;

    internal ValidatedGraph(ArchetypeGraph archetypeGraph)
    {
        ArchetypeGraph = archetypeGraph;
    }
}