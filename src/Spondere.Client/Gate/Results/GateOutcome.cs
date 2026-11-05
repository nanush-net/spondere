namespace Spondere.Client.Gate;

/// <summary>The aggregated outcome of a gate submission.</summary>
/// <remarks>Aggregation is a cascade, most strict wins: deny, then hold, then permit. Consumption is stamped at arrival and never returned as an outcome.</remarks>
internal enum GateOutcome
{
    /// <summary>All evaluators permit; the node may execute the tool.</summary>
    Permit,

    /// <summary>At least one evaluator denies; the node returns an error message to the LLM.</summary>
    Deny,
}
