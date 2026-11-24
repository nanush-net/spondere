using Spondere.Abstractions.Gate;

namespace Spondere.Client.Gate;

/// <summary>The single enforcement point between agent intent and agent effect.</summary>
/// <remarks>
/// Pure, deterministic code - no LLM mediates a decision. From the caller's perspective evaluation is synchronous:
/// <see cref="IGate.EvaluateAsync"/> returns when the decision is final, including after a hold resolved.
/// </remarks>
internal interface IGate
{
    /// <summary>Evaluates one tool call against policy.</summary>
    /// <param name="request">The whole tool call as submitted.</param>
    /// <param name="cancellationToken">Cancels the evaluation; a canceled evaluation abandons any hold it started.</param>
    /// <returns>The final decision. Never null.</returns>
    Task<GateResult> EvaluateAsync(GateRequest request, CancellationToken cancellationToken);

    /// <summary>Releases a run's transient gate state.</summary>
    /// <remarks>Called at run release, after the terminal event is durable; registered evaluators drop their per-run state.</remarks>
    /// <param name="runId">Id of the released run.</param>
    void CleanupRun(Guid runId);

    /// <summary>Delivers a hold's resolution back to the parked evaluation.</summary>
    /// <remarks>Idempotent per request: the first resolution wins; a duplicate is rejected. Infrastructure-facing seam.</remarks>
    /// <param name="resolution">The user's resolution, bound to its request by id.</param>
    /// <param name="cancellationToken">Cancels the delivery.</param>
    /// <returns>True when the resolution was accepted; false when no hold waits for it or one already resolved.</returns>
    Task<bool> ResolveHoldAsync(GateHoldResolution resolution, CancellationToken cancellationToken);
}
