using Spondere.Abstractions.Gate;

namespace Spondere.Client.Gate;

/// <summary>What one evaluator returns from its pipeline, and its line in the final result's observable trail.</summary>
/// <remarks>
/// The gate files each evaluator's returned result verbatim into the final result's trail. Consume is stamped at
/// arrival inside the consume stage and never returned as an outcome; the aggregate cascade reads permit, deny,
/// and hold only.
/// </remarks>
internal sealed class GateEvaluatorResult
{
    /// <summary>Creates an evaluator result.</summary>
    /// <param name="resourceType">Resource type the evaluator owns.</param>
    /// <param name="outcome">Outcome the pipeline reached; the strictest of its stages.</param>
    /// <param name="reason">Human-readable reason for the outcome.</param>
    /// <param name="pathEnvelope">The compiled path envelope on a Path-resource permit, or null.</param>
    /// <param name="holdType">The type of hold: budget or supervision</param>
    /// <param name="budget">The budget usage for a budget-exhaustion hold, or null otherwise.</param>
    internal GateEvaluatorResult(
        string resourceType,
        GateEvaluatorOutcome outcome,
        string reason,
        GatePathEnvelope? pathEnvelope = null,
        GateHoldType? holdType = null,
        GateBudgetHold? budget = null)
    {
        ResourceType = resourceType;
        Outcome = outcome;
        Reason = reason;
        PathEnvelope = pathEnvelope;
        HoldType = holdType;
        Budget = budget;
    }

    /// <summary>Resource type the evaluator owns.</summary>
    internal string ResourceType { get; }

    /// <summary>Outcome the pipeline reached; the strictest of its stages.</summary>
    internal GateEvaluatorOutcome Outcome { get; }

    /// <summary>Human-readable reason for the outcome.</summary>
    internal string Reason { get; }

    /// <summary>The compiled path envelope on a Path-resource permit, or null.</summary>
    internal GatePathEnvelope? PathEnvelope { get; }

    /// <summary>The kind of hold, when the outcome is Hold; null otherwise.</summary>
    internal GateHoldType? HoldType { get; }

    /// <summary>The budget usage for a budget-exhaustion hold, or null otherwise.</summary>
    internal GateBudgetHold? Budget { get; }

    public static GateEvaluatorResult Permit(string resourceType, string reason, GatePathEnvelope? envelope = null) => new(
        resourceType,
        GateEvaluatorOutcome.Permit,
        reason,
        envelope);

    public static GateEvaluatorResult Deny(string resourceType, string reason) => new(
        resourceType,
        GateEvaluatorOutcome.Deny,
        reason);

    public static GateEvaluatorResult EndRun(string resourceType, string reason) => new(
        resourceType,
        GateEvaluatorOutcome.EndRun,
        reason);

    public static GateEvaluatorResult Hold(string resourceType, string reason, GateHoldType holdType, GateBudgetHold? budget = null) => new(
        resourceType,
        GateEvaluatorOutcome.Hold,
        reason,
        holdType: holdType,
        budget: budget);
}
