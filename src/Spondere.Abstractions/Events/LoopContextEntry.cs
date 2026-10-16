namespace Spondere.Abstractions.Events;

/// <summary>One iteration of a loop a node is running inside.</summary>
/// <remarks>Envelopes nest these entries; an item flattens to a single iteration.</remarks>
public sealed record LoopContextEntry
{
    /// <summary>The id of the loop node that owns the iteration.</summary>
    public string LoopNodeId { get; }

    /// <summary>The iteration number within the loop.</summary>
    public int Iteration { get; }

    /// <summary>Creates a loop context entry.</summary>
    /// <param name="loopNodeId">Id of the loop node that owns the iteration.</param>
    /// <param name="iteration">Iteration number within the loop.</param>
    public LoopContextEntry(string loopNodeId, int iteration)
    {
        LoopNodeId = loopNodeId;
        Iteration = iteration;
    }
}
