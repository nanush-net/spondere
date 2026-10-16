namespace Spondere.Client.Projections;

/// <summary>One rule: when an event matches every filter, the rule's action runs against the state.</summary>
/// <remarks>The definition holds the rules in order, and the engine evaluates each event against each rule.</remarks>
internal sealed record ReducerRule
{
    /// <summary>The conditions the event must match.</summary>
    /// <value>Empty when the rule matches every event.</value>
    public IReadOnlyList<FilterCondition> Filters { get; }

    /// <summary>The action to run when the event matches.</summary>
    public RuleAction Action { get; }

    /// <summary>Creates a reducer rule.</summary>
    /// <param name="filters">Conditions the event must match.</param>
    /// <param name="action">Action to run when the event matches.</param>
    public ReducerRule(IReadOnlyList<FilterCondition> filters, RuleAction action)
    {
        Filters = filters;
        Action = action;
    }
}
