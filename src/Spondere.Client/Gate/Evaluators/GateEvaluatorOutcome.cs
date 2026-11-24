namespace Spondere.Client.Gate;

/// <summary>One evaluator's outcome within its own pipeline.</summary>
/// <remarks>
/// Consume is stamped at arrival inside the consume stage and never returned as an outcome; the aggregate cascade
/// reads permit, deny, and hold only.
/// </remarks>
internal enum GateEvaluatorOutcome
{
    /// <summary>The stage pipeline found no objection.</summary>
    Permit,

    /// <summary>A stage denied the call.</summary>
    Deny,

    /// <summary>A stage requires a human resolution before the call proceeds.</summary>
    Hold,

    EndRun
}
