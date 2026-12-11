using Spondere.Abstractions.Tools;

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
    public TaskCompletionSource WorkCompleted { get; internal set; }

    /// <summary>Whether the pre-terminal phase is suppressed for this run.</summary>
    /// <remarks>
    /// Set when the run is a cleanup run: it exists to run a stuck run's pre-abort work, so running its own
    /// pre-terminal phase when it ends would fire the triggers it was started to stand in for.
    /// </remarks>
    public bool SuppressPreTerminalTriggers { get; }

    /// <summary>The tools the graph's nodes provide by their presence, collected at runtime build.</summary>
    /// <value>Empty when no node in the graph declares a provided tool.</value>
    public IReadOnlyList<ProvidedToolDeclaration> ProvidedTools { get; }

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

    /// <summary>Whether the re-armed work gate admits work despite a stop request.</summary>
    /// <remarks>Set by <see cref="ReArmWorkCompleted"/> and cleared by <see cref="MarkCompleting"/>. Lets the pre-terminal phase run after a stop while regular triggers stay rejected.</remarks>
    private bool _preTerminalAdmission;

    /// <summary>Whether the run is in its pre-terminal phase.</summary>
    /// <remarks>True from <see cref="ReArmWorkCompleted"/> until <see cref="MarkCompleting"/>. Nodes started in this window run under a token a stop request cannot cancel, because the stop that led here is exactly what the phase exists to outlive.</remarks>
    internal bool InPreTerminalPhase => _preTerminalAdmission;

    /// <summary>Creates the state for a run.</summary>
    /// <param name="runId">The run's id.</param>
    /// <param name="streamId">The stream the run belongs to.</param>
    /// <param name="suppressPreTerminalTriggers">True to suppress the pre-terminal phase when this run ends; a cleanup run passes true.</param>
    /// <param name="providedTools">The tools the graph's nodes declare, collected at runtime build. Null means none.</param>
    public GraphRunState(Guid runId, string streamId, bool suppressPreTerminalTriggers = false, IReadOnlyList<ProvidedToolDeclaration>? providedTools = null)
    {
        RunId = runId;
        StreamId = streamId;
        ProvidedTools = providedTools ?? [];
        SuppressPreTerminalTriggers = suppressPreTerminalTriggers;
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
            if ((Stopped && !_preTerminalAdmission) || WorkCompleted.Task.IsCompleted)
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

    /// <summary>Replaces <see cref="WorkCompleted"/> with a fresh source, re-opening work admission for the pre-terminal phase.</summary>
    /// <remarks>Called by the runtime before the pre-terminal trigger nodes are fired; the run accepts work again until the new source resolves.</remarks>
    internal void ReArmWorkCompleted()
    {
        lock (_stateLock)
        {
            _preTerminalAdmission = true;
            WorkCompleted = new TaskCompletionSource();
        }
    }

    /// <summary>Releases the abort timeout timer, if any.</summary>
    internal void Dispose()
    {
        _abortTimeoutCts?.Dispose();
        _abortTimeoutCts = null;
    }

    /// <summary>Moves the run into its completing phase.</summary>
    /// <remarks>No node is running, the terminal event is being emitted, and no further work is admitted.</remarks>
    internal void MarkCompleting()
    {
        lock (_stateLock)
        {
            _preTerminalAdmission = false;
            Phase = RunPhase.Completing;
        }
    }

    /// <summary>Signals that the run is fully finished.</summary>
    internal void ResolveCompletion() => Completion.TrySetResult();
}
