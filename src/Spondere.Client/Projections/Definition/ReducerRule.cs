namespace Spondere.Client.Projections;

// A reducer rule: when an event matches all filter conditions, execute the
// action against the projection state. The definition holds an ordered list
// of rules; the engine evaluates each event against each rule. (D-ES-026)
internal sealed record ReducerRule
{
    public IReadOnlyList<FilterCondition> Filters { get; }

    public RuleAction Action { get; }

    public ReducerRule(IReadOnlyList<FilterCondition> filters, RuleAction action)
    {
        Filters = filters;
        Action = action;
    }
}