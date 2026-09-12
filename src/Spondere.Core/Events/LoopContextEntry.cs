namespace Spondere.Core.Events;

public sealed record LoopContextEntry
{
    public string LoopNodeId { get; }
    public int Iteration { get; }

    public LoopContextEntry(string loopNodeId, int iteration)
    {
        LoopNodeId = loopNodeId;
        Iteration = iteration;
    }
}
