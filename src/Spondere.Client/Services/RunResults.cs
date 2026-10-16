namespace Spondere.Client.Services;

/// <summary>The outcome of starting a run.</summary>
/// <remarks>An expected failure is a typed value, not an exception.</remarks>
public sealed record RunStartResult
{
    /// <summary>The outcome's status.</summary>
    public RunStartStatus Status { get; }

    /// <summary>The reason the start failed.</summary>
    /// <value>Set when the status is Failed; null otherwise.</value>
    public string? Error { get; }

    private RunStartResult(RunStartStatus status, string? error)
    {
        Status = status;
        Error = error;
    }

    /// <summary>A start that began a run.</summary>
    public static RunStartResult Started => new(RunStartStatus.Started, null);

    /// <summary>A start refused because the stream already has a run.</summary>
    public static RunStartResult AlreadyRunning => new(RunStartStatus.AlreadyRunning, null);

    /// <summary>A start that failed.</summary>
    /// <param name="error">Reason for the failure.</param>
    /// <returns>A failed result carrying the reason. Never null.</returns>
    public static RunStartResult Failed(string error) => new(RunStartStatus.Failed, error);
}

/// <summary>The outcome of starting a run.</summary>
public enum RunStartStatus
{
    /// <summary>The run started.</summary>
    Started,

    /// <summary>The stream already has a run.</summary>
    AlreadyRunning,

    /// <summary>The run did not start.</summary>
    Failed
}

/// <summary>The outcome of invoking a trigger.</summary>
public sealed record RunInvokeResult
{
    /// <summary>The outcome's status.</summary>
    public RunInvokeStatus Status { get; }

    private RunInvokeResult(RunInvokeStatus status) => Status = status;

    /// <summary>An invocation delivered to a running stream.</summary>
    public static RunInvokeResult Invoked => new(RunInvokeStatus.Invoked);

    /// <summary>An invocation refused because the stream is not running.</summary>
    public static RunInvokeResult NotRunning => new(RunInvokeStatus.NotRunning);
}

/// <summary>The outcome of invoking a trigger.</summary>
public enum RunInvokeStatus
{
    /// <summary>The trigger was delivered.</summary>
    Invoked,

    /// <summary>The stream is not running.</summary>
    NotRunning
}
