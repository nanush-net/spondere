using Spondere.Core.Events;

namespace Spondere.Client.Projections;

// Event reducer: evaluates reducer rules against events and applies actions
// to projection state. Holds no runtime state - receives the definition at
// construction and the state through parameters. (D-ES-017 layer 1, D-ES-026)
internal sealed class ProjectionReducer
{
    private readonly ProjectionDefinition _definition;

    internal ProjectionReducer(ProjectionDefinition definition)
    {
        _definition = definition;
    }

    // Process an event: evaluate each rule, execute matching actions.
    // Returns true if any rule matched (caller may use this for logging).
    internal void ReduceEvent(ProjectionState state, string eventStreamId, EventEnvelope envelope)
    {
        foreach (ReducerRule rule in _definition.Rules)
        {
            if (!FieldValueExtractor.MatchesFilters(rule.Filters, envelope))
                continue;

            ExecuteAction(state, rule.Action, eventStreamId, envelope);
        }

        if (envelope.Seq is not null && envelope.Seq.Value > state.LastSeq)
            state.LastSeq = envelope.Seq.Value;
    }

    private static void ExecuteAction(ProjectionState state, RuleAction action, string eventStreamId, EventEnvelope envelope)
    {
        switch (action.ActionType)
        {
            case RuleActionType.Set:
                ExecuteSet(state, action, eventStreamId, envelope);
                break;

            case RuleActionType.Append:
                ExecuteAppend(state, action, eventStreamId, envelope);
                break;

            case RuleActionType.Update:
                ExecuteUpdate(state, action, eventStreamId, envelope);
                break;
        }
    }

    private static void ExecuteSet(ProjectionState state, RuleAction action, string eventStreamId, EventEnvelope envelope)
    {
        if (!state.ValueSlots.ContainsKey(action.TargetSlot))
            return;

        FieldMapping mapping = action.SetFields[0];
        object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null);
        state.ValueSlots[action.TargetSlot] = value;
    }

    private static void ExecuteAppend(ProjectionState state, RuleAction action, string eventStreamId, EventEnvelope envelope)
    {
        if (!state.CollectionSlots.TryGetValue(action.TargetSlot, out List<CollectionItem>? collection))
            return;

        CollectionItem item = new();
        foreach (FieldMapping mapping in action.SetFields)
        {
            object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null);
            item.SetField(mapping.TargetItemFieldName, value);
        }

        collection.Add(item);
    }

    private static void ExecuteUpdate(ProjectionState state, RuleAction action, string eventStreamId, EventEnvelope envelope)
    {
        if (!state.CollectionSlots.TryGetValue(action.TargetSlot, out List<CollectionItem>? collection))
            return;

        if (action.MatchConditions is null)
            return;

        foreach (CollectionItem item in collection)
        {
            if (!FieldValueExtractor.MatchesItem(action.MatchConditions, item, eventStreamId, envelope, streamNodeId: null, streamRunId: null))
                continue;

            foreach (FieldMapping mapping in action.SetFields)
            {
                object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null);
                item.SetField(mapping.TargetItemFieldName, value);
            }
        }
    }
}