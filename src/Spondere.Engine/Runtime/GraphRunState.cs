namespace Spondere.Engine.Runtime;

internal sealed record GraphRunState
{
    public Guid RunId { get; }

    public int InFlight { get; private set; }

    public CancellationToken CancellationToken { get; }

    public TaskCompletionSource Completion { get; }

    public bool Stopped { get; private set; }

    public string? StopReason { get; private set; }

    private readonly CancellationTokenSource _cancellationSource;

    public GraphRunState(Guid runId)
    {
        RunId = runId;
        _cancellationSource = new CancellationTokenSource();
        CancellationToken = _cancellationSource.Token;
        Completion = new TaskCompletionSource();
    }

    // Full halt: idempotent; first caller records the outcome and cancels the token.
    internal void Stop(string? reason)
    {
        if (Stopped)
            return;

        Stopped = true;
        StopReason = reason;
        _cancellationSource.Cancel();
    }

    // Node-start admissibility in one atomic step (drain window): no node starts
    // after Stop; on success the in-flight count is claimed in the same step.
    internal bool TryBeginNode()
    {
        if (Stopped)
            return false;

        InFlight++;
        return true;
    }

    internal bool TryEndNode()
    {
        InFlight--;
        return InFlight == 0;
    }
}