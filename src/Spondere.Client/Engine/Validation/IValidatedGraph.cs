using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>The internal visible validated graph</summary>
/// <remarks>
/// Only the graph validator can create a validated graph.
/// The runtime takes this interface, and never a raw graph, so a run cannot start from a graph
/// that has not been validated.
/// </remarks>
internal interface IValidatedGraph
{
    /// <summary>The validated graph data.</summary>
    ArchetypeGraph ArchetypeGraph { get; }

    /// <summary>The validated graph's nodes.</summary>
    IReadOnlyList<GraphNode> Nodes { get; }

    /// <summary>The validated graph's edges.</summary>
    IReadOnlyList<GraphEdge> Edges { get; }

    /// <summary>The validated graph's fingerprint.</summary>
    string GraphHash { get; }

    /// <summary>The loop entries enclosing each node, keyed by node id.</summary>
    IReadOnlyDictionary<string, IReadOnlyList<string>> LoopEntryIdsByNodeId { get; }

    /// <summary>The keys of the edges that close a loop.</summary>
    IReadOnlyList<string> BackEdgeKeys { get; }
}
