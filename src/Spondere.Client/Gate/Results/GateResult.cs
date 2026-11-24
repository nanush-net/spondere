using Spondere.Abstractions.Capabilities.ToolCalls;
using Spondere.Abstractions.Gate;
using Spondere.Client.Gate.Results;

namespace Spondere.Client.Gate;

/// <summary>The gate's final decision on one tool call.</summary>
/// <remarks>
/// From the caller's perspective evaluation is synchronous: the method returns when the decision is final,
/// including after a hold resolved. The final result returns to the parked task; the node sees one call that took longer.
/// </remarks>
internal sealed class GateResult
{
    /// <summary>Creates a final gate result.</summary>
    /// <param name="outcome">Aggregated outcome.</param>
    /// <param name="reason">Human-readable reason, for the LLM error message and the event.</param>
    /// <param name="evaluatorResults">The observable trail: each evaluator's returned result, filed verbatim.</param>
    /// <param name="holdResolution">Present when a hold resolved; names the hold, not the stage that produced it.</param>
    /// <param name="envelope">For Path-resource permits: the compiled authorization the capabilities apply.</param>
    internal GateResult(
        GateOutcome outcome,
        string reason,
        IReadOnlyList<GateEvaluatorResult> evaluatorResults,
        GateHoldResolution? holdResolution = null,
        GatePathEnvelope? envelope = null)
    {
        Outcome = outcome;
        Reason = reason;
        EvaluatorResults = evaluatorResults;
        HoldResolution = holdResolution;
        Envelope = envelope;
    }

    /// <summary>Aggregated outcome: permit or deny.</summary>
    internal GateOutcome Outcome { get; }

    /// <summary>Human-readable reason, for the LLM error message and the event.</summary>
    internal string Reason { get; }

    /// <summary>The observable trail: each evaluator's returned result, filed verbatim.</summary>
    internal IReadOnlyList<GateEvaluatorResult> EvaluatorResults { get; }

    /// <summary>Present when a hold resolved: the resolution object.</summary>
    internal GateHoldResolution? HoldResolution { get; }

    /// <summary>For Path-resource permits: the compiled authorization object the capabilities apply.</summary>
    internal GatePathEnvelope? Envelope { get; }
}
