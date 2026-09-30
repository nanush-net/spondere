namespace Spondere.Client.Services;

// Typed results for run operations (section 3: expected failures are data).
// Errors are typed objects, not strings thrown as exceptions.

public sealed record RunStartResult
{
    public RunStartStatus Status { get; }
    public string? Error { get; }

    private RunStartResult(RunStartStatus status, string? error)
    {
        Status = status;
        Error = error;
    }

    public static RunStartResult Started => new(RunStartStatus.Started, null);
    public static RunStartResult AlreadyRunning => new(RunStartStatus.AlreadyRunning, null);
    public static RunStartResult Failed(string error) => new(RunStartStatus.Failed, error);
}

public enum RunStartStatus { Started, AlreadyRunning, Failed }

public sealed record RunInvokeResult
{
    public RunInvokeStatus Status { get; }

    private RunInvokeResult(RunInvokeStatus status) => Status = status;

    public static RunInvokeResult Invoked => new(RunInvokeStatus.Invoked);
    public static RunInvokeResult NotRunning => new(RunInvokeStatus.NotRunning);
}

public enum RunInvokeStatus { Invoked, NotRunning }