namespace Spondere.Engine.Runtime;

internal sealed record GraphRunState
{
    public Guid RunId { get; }

    // Run identity metadata (D-GE-064): the stream the run belongs to. Read by
    // the run-scoped IEventStreamAccess factory to bind the provider to its stream.
    public string StreamId { get; }

    public int ActiveNodeCount { get; private set; }

    public CancellationToken CancellationToken { get; }

    public TaskCompletionSource Completion { get; }

    // Fires when ActiveNodeCount reaches zero. The lifecycle continuation
    // (terminal event, release) runs before Completion resolves.
    public TaskCompletionSource WorkCompleted { get; }

    public RunPhase Phase { get; private set; } = RunPhase.Active;

    public bool Stopped { get; private set; }

    public string? StopReason { get; private set; }

    private readonly CancellationTokenSource _cancellationSource;

    public GraphRunState(Guid runId, string streamId)
    {
        RunId = runId;
        StreamId = streamId;
        _cancellationSource = new CancellationTokenSource();
        CancellationToken = _cancellationSource.Token;
        Completion = new TaskCompletionSource();
        WorkCompleted = new TaskCompletionSource();
    }

    // Full halt: idempotent; first caller records the outcome and cancels the token.
    internal void RequestStop(string? reason)
    {
        if (Stopped)
            return;

        Stopped = true;
        StopReason = reason;
        _cancellationSource.Cancel();

        // A stopped run with no active nodes never completes a node, so the
        // work-completed signal fires here too.
        if (ActiveNodeCount == 0)
            MarkWorkCompleted();
    }

    // Work admission in one atomic step: no node starts after RequestStop or
    // once work is complete - a rejected admission parks the delivery.
    internal bool TryAcceptWork()
    {
        if (Stopped || WorkCompleted.Task.IsCompleted)
            return false;

        ActiveNodeCount++;
        return true;
    }

    internal bool TryReleaseWork()
    {
        ActiveNodeCount--;
        return ActiveNodeCount == 0;
    }

    // No active nodes remaining.
    internal void MarkWorkCompleted() => WorkCompleted.TrySetResult();

    // Completing: no active nodes, terminal event emitting, no joins.
    internal void MarkCompleting() => Phase = RunPhase.Completing;

    // Public completion resolves only after the terminal event is durable and
    // runtime state is released.
    internal void ResolveCompletion() => Completion.TrySetResult();
}
