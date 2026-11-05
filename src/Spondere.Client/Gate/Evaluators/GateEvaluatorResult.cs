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
    /// <param name="consumed">True when the consume stage stamped a budget unit at arrival.</param>
    /// <param name="carry">The scope envelope on a scope permit, or null.</param>
    internal GateEvaluatorResult(
        string resourceType,
        GateEvaluatorOutcome outcome,
        string reason,
        bool consumed = false,
        GatePathScopeEnvelope? carry = null)
    {
        ResourceType = resourceType;
        Outcome = outcome;
        Reason = reason;
        Consumed = consumed;
        Carry = carry;
    }

    /// <summary>Resource type the evaluator owns.</summary>
    internal string ResourceType { get; }

    /// <summary>Outcome the pipeline reached; the strictest of its stages.</summary>
    internal GateEvaluatorOutcome Outcome { get; }

    /// <summary>Human-readable reason for the outcome.</summary>
    internal string Reason { get; }

    /// <summary>True when the consume stage stamped a budget unit at arrival.</summary>
    internal bool Consumed { get; }

    /// <summary>The scope envelope on a scope permit, or null.</summary>
    internal GatePathScopeEnvelope? Carry { get; }
}
