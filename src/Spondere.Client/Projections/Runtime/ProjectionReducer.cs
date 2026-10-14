using Spondere.Abstractions.Events;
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

    // Process an event: evaluate each rule, execute matching actions, and
    // return the accumulated change (which slots were touched). Returns an
    // empty change when no rule matched.
    internal ProjectionChange ReduceEvent(ProjectionState state, string eventStreamId, EventEnvelope envelope)
    {
        List<string> changedValueSlots = [];
        List<ProjectionChange.CollectionChange> collectionChanges = [];

        foreach (ReducerRule rule in _definition.Rules)
        {
            if (!FieldValueExtractor.MatchesFilters(rule.Filters, envelope))
                continue;

            ExecuteAction(state, rule.Action, eventStreamId, envelope, changedValueSlots, collectionChanges);
        }

        if (envelope.Seq is not null && envelope.Seq.Value > state.LastSeq)
            state.LastSeq = envelope.Seq.Value;

        return new ProjectionChange(changedValueSlots, collectionChanges);
    }

    private static void ExecuteAction(
        ProjectionState state,
        RuleAction action,
        string eventStreamId,
        EventEnvelope envelope,
        List<string> changedValueSlots,
        List<ProjectionChange.CollectionChange> collectionChanges)
    {
        switch (action.ActionType)
        {
            case RuleActionType.Set:
                string? setSlot = ExecuteSet(state, action, eventStreamId, envelope);
                if (setSlot is not null)
                    changedValueSlots.Add(setSlot);
                break;

            case RuleActionType.Append:
                (string SlotName, CollectionItem AddedItem)? appended = ExecuteAppend(state, action, eventStreamId, envelope);
                if (appended is not null)
                    collectionChanges.Add(new ProjectionChange.CollectionChange(appended.Value.SlotName, [appended.Value.AddedItem], []));
                break;

            case RuleActionType.Update:
                (string SlotName, List<CollectionItem> UpdatedItems)? updated = ExecuteUpdate(state, action, eventStreamId, envelope);
                if (updated is not null)
                    collectionChanges.Add(new ProjectionChange.CollectionChange(updated.Value.SlotName, [], updated.Value.UpdatedItems));
                break;

            case RuleActionType.Upsert:
                (string SlotName, List<CollectionItem> AddedItems, List<CollectionItem> UpdatedItems)? upserted =
                    ExecuteUpsert(state, action, eventStreamId, envelope);
                if (upserted is not null)
                    collectionChanges.Add(new ProjectionChange.CollectionChange(
                        upserted.Value.SlotName, upserted.Value.AddedItems, upserted.Value.UpdatedItems));
                break;
        }
    }

    // Returns the value slot name that was set, or null if the slot does not exist.
    private static string? ExecuteSet(ProjectionState state, RuleAction action, string eventStreamId, EventEnvelope envelope)
    {
        if (!state.ValueSlots.ContainsKey(action.TargetSlot))
            return null;

        FieldMapping mapping = action.SetFields[0];
        object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null);
        state.ValueSlots[action.TargetSlot] = value;

        return action.TargetSlot;
    }

    // Returns the target slot name + the appended item, or null if the slot does not exist.
    private static (string SlotName, CollectionItem AddedItem)? ExecuteAppend(
        ProjectionState state,
        RuleAction action,
        string eventStreamId,
        EventEnvelope envelope)
    {
        if (!state.CollectionSlots.TryGetValue(action.TargetSlot, out List<CollectionItem>? collection))
            return null;

        CollectionItem item = new();
        foreach (FieldMapping mapping in action.SetFields)
        {
            object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null);
            item.SetField(mapping.TargetItemFieldName, value);
        }

        collection.Add(item);

        return (action.TargetSlot, item);
    }

    // Returns the target slot name + the items updated, or null if the slot
    // does not exist or the action carries no match conditions.
    private static (string SlotName, List<CollectionItem> UpdatedItems)? ExecuteUpdate(
        ProjectionState state,
        RuleAction action,
        string eventStreamId,
        EventEnvelope envelope)
    {
        if (!state.CollectionSlots.TryGetValue(action.TargetSlot, out List<CollectionItem>? collection))
            return null;

        if (action.MatchConditions is null)
            return null;

        List<CollectionItem> updatedItems = [];

        foreach (CollectionItem item in collection)
        {
            if (!FieldValueExtractor.MatchesItem(action.MatchConditions, item, eventStreamId, envelope, streamNodeId: null, streamRunId: null))
                continue;

            foreach (FieldMapping mapping in action.SetFields)
            {
                object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null);
                item.SetField(mapping.TargetItemFieldName, value);
            }

            updatedItems.Add(item);
        }

        return (action.TargetSlot, updatedItems);
    }

    // Match-or-create. Updates matching items; if none match, creates one from
    // MatchConditions (the identifying fields) plus SetFields (the values). This
    // is the event-side equivalent of the stream binding's GetOrCreate - it lets
    // a finalizing rule create the item it targets when no live stream did.
    private static (string SlotName, List<CollectionItem> AddedItems, List<CollectionItem> UpdatedItems)? ExecuteUpsert(
        ProjectionState state,
        RuleAction action,
        string eventStreamId,
        EventEnvelope envelope)
    {
        if (!state.CollectionSlots.TryGetValue(action.TargetSlot, out List<CollectionItem>? collection))
            return null;

        if (action.MatchConditions is null)
            return null;

        List<CollectionItem> updatedItems = [];

        foreach (CollectionItem item in collection)
        {
            if (!FieldValueExtractor.MatchesItem(action.MatchConditions, item, eventStreamId, envelope, streamNodeId: null, streamRunId: null))
                continue;

            foreach (FieldMapping mapping in action.SetFields)
            {
                object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null);
                item.SetField(mapping.TargetItemFieldName, value);
            }

            updatedItems.Add(item);
        }

        if (updatedItems.Count > 0)
            return (action.TargetSlot, [], updatedItems);

        // No match: create the item. Match conditions carry the identifying
        // fields (node_id, run_id); set fields carry the values.
        CollectionItem created = new();
        foreach (FieldMapping mapping in action.MatchConditions)
        {
            object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null);
            created.SetField(mapping.TargetItemFieldName, value);
        }

        foreach (FieldMapping mapping in action.SetFields)
        {
            object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null);
            created.SetField(mapping.TargetItemFieldName, value);
        }

        collection.Add(created);

        return (action.TargetSlot, [created], []);
    }
}
