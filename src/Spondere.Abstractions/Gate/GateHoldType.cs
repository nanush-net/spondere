namespace Spondere.Abstractions.Gate;

/// <summary>The kind of hold the gate issued.</summary>
/// <remarks>
/// The UI reads this to decide which controls to show: supervision holds show approve/deny,
/// budget-exhaustion holds also show the grant-units input.
/// </remarks>
public enum GateHoldType
{
    /// <summary>The hold comes from a supervision rule: a policy requires human approval for this operation.</summary>
    Supervision,

    /// <summary>The hold comes from budget exhaustion: a budget channel spent its limit and the rule is HITL.</summary>
    BudgetExhaustion,
}
