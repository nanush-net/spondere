namespace Spondere.Client.Engine.Runtime;

/// <summary>The state of one run.</summary>
/// <remarks>
/// Carries the run's identity, its cancellation token, and the signals that drive its lifecycle. A run
/// accepts work until it is stopped or its work completes.
/// </remarks>
internal sealed record GraphRunState
{
    /// <summary>The run's id.</summary>
    public Guid RunId { get; }

    /// <summary>The stream the run belongs to.</summary>
    /// <value>Read by the run-scoped stream-access factory to bind its provider to the stream.</value>
    public string StreamId { get; }

    /// <summary>The number of nodes currently running.</summary>
    public int ActiveNodeCount { get; private set; }

    /// <summary>The token that cancels the run's work.</summary>
    public CancellationToken CancellationToken { get; }

    /// <summary>Resolves when the run is fully finished.</summary>
    /// <value>Resolves only after the terminal event is durable and runtime state is released.</value>
    public TaskCompletionSource Completion { get; }

    /// <summary>Resolves when no node is running.</summary>
    /// <value>The lifecycle continuation runs before this resolves, so the terminal event is emitted first.</value>
    public TaskCompletionSource WorkCompleted { get; }

    /// <summary>The run's lifecycle phase.</summary>
    public RunPhase Phase { get; private set; } = RunPhase.Active;

    /// <summary>Whether the run was stopped.</summary>
    public bool Stopped { get; private set; }

    /// <summary>The reason the run was stopped.</summary>
    /// <value>Null when the run was not stopped, or when it was stopped without a reason.</value>
    public string? StopReason { get; private set; }

    private readonly CancellationTokenSource _cancellationSource;
    private CancellationTokenSource? _abortTimeoutCts;
    private readonly object _stateLock = new();

    /// <summary>Creates the state for a run.</summary>
    /// <param name="runId">The run's id.</param>
    /// <param name="streamId">The stream the run belongs to.</param>
    public GraphRunState(Guid runId, string streamId)
    {
        RunId = runId;
        StreamId = streamId;
        _cancellationSource = new CancellationTokenSource();
        CancellationToken = _cancellationSource.Token;
        Completion = new TaskCompletionSource();
        WorkCompleted = new TaskCompletionSource();
    }

    /// <summary>Stops the run and cancels its work.</summary>
    /// <remarks>
    /// Idempotent: the first caller records the outcome and cancels the token; a later call does nothing. A
    /// run stopped with no node running signals that its work is complete here, because no node will
    /// complete to signal it otherwise.
    /// </remarks>
    /// <param name="reason">Reason for the stop, or null.</param>
    internal void RequestStop(string? reason)
    {
        bool noActiveWork;
        lock (_stateLock)
        {
            if (Stopped)
                return;

            Stopped = true;
            StopReason = reason;
            noActiveWork = ActiveNodeCount == 0;
        }

        _cancellationSource.Cancel();

        _abortTimeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        _abortTimeoutCts.Token.Register(static state => ((TaskCompletionSource)state!).TrySetResult(), WorkCompleted);

        if (noActiveWork)
            MarkWorkCompleted();
    }

    /// <summary>Admits one node's work to the run.</summary>
    /// <remarks>Admission is atomic with the run's state, so no node starts after the run is stopped or once its work is complete.</remarks>
    /// <returns>True when the work was admitted; false when the run is stopped or its work is complete.</returns>
    internal bool TryAcceptWork()
    {
        lock (_stateLock)
        {
            if (Stopped || WorkCompleted.Task.IsCompleted)
                return false;

            ActiveNodeCount++;
            return true;
        }
    }

    /// <summary>Releases one node's work from the run.</summary>
    /// <returns>True when no node is running after the release; false otherwise.</returns>
    internal bool TryReleaseWork()
    {
        lock (_stateLock)
        {
            ActiveNodeCount--;
            return ActiveNodeCount == 0;
        }
    }

    /// <summary>Signals that no node is running.</summary>
    internal void MarkWorkCompleted() => WorkCompleted.TrySetResult();

    /// <summary>Releases the abort timeout timer, if any.</summary>
    internal void Dispose()
    {
        _abortTimeoutCts?.Dispose();
        _abortTimeoutCts = null;
    }

    /// <summary>Moves the run into its completing phase.</summary>
    /// <remarks>No node is running, the terminal event is being emitted, and no further work is admitted.</remarks>
    internal void MarkCompleting() => Phase = RunPhase.Completing;

    /// <summary>Signals that the run is fully finished.</summary>
    internal void ResolveCompletion() => Completion.TrySetResult();
}
