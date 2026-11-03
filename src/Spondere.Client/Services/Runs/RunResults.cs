namespace Spondere.Client.Services.Runs;

/// <summary>The outcome of creating or disposing a stream's runtime.</summary>
/// <remarks>
/// An expected failure is a typed value, not an exception.
/// The result reports the runtime's state after the request and nothing else: the runtime and the archetype it
/// runs belong to the service that owns them, so a caller reads them from the service rather than from this
/// outcome.
/// One type covers both directions because both are the same concern - a lifecycle request against a stream -
/// and the state is what the caller acts on either way. Whether the request built the runtime or found it, or
/// released it or found it already gone, is not a distinction a caller can use: the state is.
/// </remarks>
public sealed record BuildRuntimeResult
{
    /// <summary>The runtime's state after the request.</summary>
    public BuildRuntimeStatus Status { get; }

    /// <summary>The reason the request did not take effect.</summary>
    /// <value>Set when the status is Failed; null otherwise.</value>
    public string? Error { get; }

    private BuildRuntimeResult(BuildRuntimeStatus status, string? error)
    {
        Status = status;
        Error = error;
    }

    /// <summary>A stream that has a runtime.</summary>
    public static BuildRuntimeResult Exists => new(BuildRuntimeStatus.Exists, null);

    /// <summary>A stream that has no runtime.</summary>
    public static BuildRuntimeResult Absent => new(BuildRuntimeStatus.Absent, null);

    /// <summary>A request that could not take effect, leaving the stream's runtime state unchanged.</summary>
    /// <param name="error">Reason for the failure.</param>
    /// <returns>A failed result carrying the reason. Never null.</returns>
    public static BuildRuntimeResult Failed(string error) => new(BuildRuntimeStatus.Failed, error);
}

/// <summary>A stream's runtime state after a lifecycle request.</summary>
public enum BuildRuntimeStatus
{
    /// <summary>The stream has a runtime.</summary>
    Exists,

    /// <summary>The stream has no runtime.</summary>
    Absent,

    /// <summary>The request did not take effect.</summary>
    Failed
}

/// <summary>The outcome of invoking a trigger through the trigger router.</summary>
/// <remarks>An expected failure is a typed value, not an exception.</remarks>
public sealed record TriggerInvokeResult
{
    /// <summary>The outcome's status.</summary>
    public TriggerInvokeStatus Status { get; }

    /// <summary>The reason the invocation failed.</summary>
    /// <value>Set when the status is Failed; null otherwise.</value>
    public string? Error { get; }

    private TriggerInvokeResult(TriggerInvokeStatus status, string? error)
    {
        Status = status;
        Error = error;
    }

    /// <summary>An invocation delivered to the runtime.</summary>
    public static TriggerInvokeResult Invoked => new(TriggerInvokeStatus.Invoked, null);

    /// <summary>An invocation that failed.</summary>
    /// <param name="error">Reason for the failure.</param>
    /// <returns>A failed result carrying the reason. Never null.</returns>
    public static TriggerInvokeResult Failed(string error) => new(TriggerInvokeStatus.Failed, error);
}

/// <summary>The outcome of invoking a trigger through the trigger router.</summary>
public enum TriggerInvokeStatus
{
    /// <summary>The trigger was delivered.</summary>
    Invoked,

    /// <summary>The trigger was not delivered.</summary>
    Failed
}

/// <summary>The outcome of firing a projection input control.</summary>
/// <remarks>An expected failure is a typed value, not an exception. Every status is one the caller surfaces: a
/// control that did not reach its trigger node is a fact the user needs, not a silent no-op.</remarks>
public sealed record FireControlResult
{
    /// <summary>The outcome's status.</summary>
    public FireControlStatus Status { get; }

    /// <summary>The control that was fired.</summary>
    public string ControlId { get; }

    /// <summary>Why the control did not reach a trigger node.</summary>
    /// <value>Set when the status is Failed; null otherwise.</value>
    public string? Error { get; }

    private FireControlResult(
        FireControlStatus status,
        string controlId,
        string? error)
    {
        Status = status;
        ControlId = controlId;
        Error = error;
    }

    /// <summary>A control whose event reached its trigger node.</summary>
    /// <param name="controlId">The control that was fired.</param>
    /// <returns>A fired result. Never null.</returns>
    public static FireControlResult Fired(string controlId) =>
        new(FireControlStatus.Fired, controlId, null);

    /// <summary>A control the archetype binds to no trigger node.</summary>
    /// <param name="controlId">The control that was fired.</param>
    /// <returns>A no-binding result. Never null.</returns>
    public static FireControlResult NoBinding(string controlId) =>
        new(FireControlStatus.NoBinding, controlId, null);

    /// <summary>A control whose stream has no runtime, because the runtime could not be built.</summary>
    /// <param name="controlId">The control that was fired.</param>
    /// <param name="error">Reason the runtime could not be built.</param>
    /// <returns>A runtime-creation-failed result carrying the reason. Never null.</returns>
    public static FireControlResult RuntimeCreationFailed(string controlId, string error) =>
        new(FireControlStatus.RuntimeCreationFailed, controlId, error);

    /// <summary>A control whose bound trigger node could not be invoked.</summary>
    /// <param name="controlId">The control that was fired.</param>
    /// <param name="error">Reason for the failure.</param>
    /// <returns>A failed result carrying the reason. Never null.</returns>
    public static FireControlResult Failed(string controlId, string error) =>
        new(FireControlStatus.Failed, controlId, error);
}

/// <summary>The outcome of firing a projection input control.</summary>
public enum FireControlStatus
{
    /// <summary>The control's event reached its trigger node.</summary>
    Fired,

    /// <summary>The archetype binds the control to no trigger node.</summary>
    NoBinding,

    /// <summary>The stream's runtime could not be built.</summary>
    RuntimeCreationFailed,

    /// <summary>The bound trigger node could not be invoked.</summary>
    Failed
}
