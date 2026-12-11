using Spondere.Abstractions.Events;
using Spondere.Core.Events;

namespace Spondere.Client.Projections;

/// <summary>Evaluates a projection's rules against events and applies their actions to state.</summary>
/// <remarks>Holds no runtime state: it receives the definition at construction and the state through parameters.</remarks>
internal sealed class ProjectionReducer
{
    private readonly ProjectionDefinition _definition;

    /// <summary>The item ceiling per collection slot.</summary>
    /// <value>
    /// Key: the slot's name. Value: the most items the slot retains. A slot that sets no ceiling is absent,
    /// which is what makes every append read the lookup as "no ceiling" rather than as a missing slot.
    /// </value>
    private readonly Dictionary<string, int> _maxItemsBySlot = [];

    internal ProjectionReducer(ProjectionDefinition definition)
    {
        _definition = definition;

        foreach (CollectionSlot slot in definition.StateShape.CollectionSlots)
        {
            if (slot.MaxItems is not null)
                _maxItemsBySlot[slot.Name] = slot.MaxItems.Value;
        }
    }

    /// <summary>Reduces one event into state.</summary>
    /// <remarks>
    /// Every rule is evaluated in order, and each rule whose filters match runs its action. The state's last
    /// sequence number advances to the event's sequence number when it is higher.
    /// </remarks>
    /// <param name="state">The state to reduce into.</param>
    /// <param name="eventStreamId">The event's stream id.</param>
    /// <param name="envelope">The event to reduce.</param>
    /// <returns>The change the reduction made. Empty when no rule matched.</returns>
    internal ProjectionChange ReduceEvent(ProjectionState state, string eventStreamId, EventEnvelope envelope)
    {
        List<ValueSlotChange> changedValueSlots = [];
        List<ProjectionChange.CollectionChange> collectionChanges = [];

        foreach (ReducerRule rule in _definition.Rules)
        {
            if (!FieldValueExtractor.MatchesFilters(rule.Filters, envelope))
                continue;

            ExecuteAction(state, rule.Action, eventStreamId, envelope, changedValueSlots, collectionChanges);
        }

        if (envelope.Seq is not null && envelope.Seq.Value > state.LastSeq)
            state.LastSeq = envelope.Seq.Value;

        return new ProjectionChange(changedValueSlots, collectionChanges, state.LastSeq);
    }

    private void ExecuteAction(
        ProjectionState state,
        RuleAction action,
        string eventStreamId,
        EventEnvelope envelope,
        List<ValueSlotChange> changedValueSlots,
        List<ProjectionChange.CollectionChange> collectionChanges)
    {
        switch (action.ActionType)
        {
            case RuleActionType.Set:
                (string SlotName, object? Value)? setSlot = ExecuteSet(state, action, eventStreamId, envelope);
                if (setSlot is not null)
                    changedValueSlots.Add(new ValueSlotChange(setSlot.Value.SlotName, setSlot.Value.Value));
                break;

            case RuleActionType.Append:
                (string SlotName, CollectionItem AddedItem, List<CollectionItem> RemovedItems)? appended =
                    ExecuteAppend(state, action, eventStreamId, envelope);
                if (appended is not null)
                    collectionChanges.Add(new ProjectionChange.CollectionChange(
                        appended.Value.SlotName,
                        [appended.Value.AddedItem],
                        [],
                        appended.Value.RemovedItems));
                break;

            case RuleActionType.Update:
                (string SlotName, List<CollectionItem> UpdatedItems)? updated = ExecuteUpdate(state, action, eventStreamId, envelope);
                if (updated is not null)
                    collectionChanges.Add(new ProjectionChange.CollectionChange(updated.Value.SlotName, [], updated.Value.UpdatedItems));
                break;

            case RuleActionType.Upsert:
                (string SlotName, List<CollectionItem> AddedItems, List<CollectionItem> UpdatedItems, List<CollectionItem> RemovedItems)? upserted =
                    ExecuteUpsert(state, action, eventStreamId, envelope);
                if (upserted is not null)
                    collectionChanges.Add(new ProjectionChange.CollectionChange(
                        upserted.Value.SlotName,
                        upserted.Value.AddedItems,
                        upserted.Value.UpdatedItems,
                        upserted.Value.RemovedItems));
                break;
        }
    }

    /// <summary>Sets a value slot.</summary>
    /// <param name="state">The state to write to.</param>
    /// <param name="action">The action to run.</param>
    /// <param name="eventStreamId">The event's stream id.</param>
    /// <param name="envelope">The event being reduced.</param>
    /// <returns>The name of the slot that was set with the value it holds, or null when the state declares no such slot.</returns>
    private static (string SlotName, object? Value)? ExecuteSet(ProjectionState state, RuleAction action, string eventStreamId, EventEnvelope envelope)
    {
        if (!state.ValueSlots.ContainsKey(action.TargetSlot))
            return null;

        FieldMapping mapping = action.SetFields[0];
        object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null, streamSeq: null);
        state.ValueSlots[action.TargetSlot] = value;

        return (action.TargetSlot, state.ValueSlots[action.TargetSlot]);
    }

    /// <summary>Appends an item to a collection slot.</summary>
    /// <param name="state">The state to write to.</param>
    /// <param name="action">The action to run.</param>
    /// <param name="eventStreamId">The event's stream id.</param>
    /// <param name="envelope">The event being reduced.</param>
    /// <returns>The name of the target slot, the appended item, and the items the slot's ceiling dropped, or null when the state declares no such slot.</returns>
    private (string SlotName, CollectionItem AddedItem, List<CollectionItem> RemovedItems)? ExecuteAppend(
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
            object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null, streamSeq: null);
            item.SetField(mapping.TargetItemFieldName, value);
        }

        collection.Add(item);

        return (action.TargetSlot, item, TrimToMaxItems(action.TargetSlot, collection));
    }

    /// <summary>Drops the oldest items past the slot's item ceiling.</summary>
    /// <param name="slotName">The collection slot.</param>
    /// <param name="collection">The slot's items, which are trimmed in place.</param>
    /// <returns>The items dropped. Empty when the slot sets no ceiling or holds no more than it allows.</returns>
    private List<CollectionItem> TrimToMaxItems(string slotName, List<CollectionItem> collection)
    {
        if (!_maxItemsBySlot.TryGetValue(slotName, out int maxItems) || collection.Count <= maxItems)
            return [];

        int dropCount = collection.Count - maxItems;
        List<CollectionItem> dropped = collection.GetRange(0, dropCount);
        collection.RemoveRange(0, dropCount);

        return dropped;
    }

    /// <summary>Sets fields on the items that match every match condition.</summary>
    /// <param name="state">The state to write to.</param>
    /// <param name="action">The action to run.</param>
    /// <param name="eventStreamId">The event's stream id.</param>
    /// <param name="envelope">The event being reduced.</param>
    /// <returns>The name of the target slot and the items updated, or null when the state declares no such slot or the action carries no match conditions.</returns>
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
            if (!FieldValueExtractor.MatchesItem(action.MatchConditions, item, eventStreamId, envelope, streamNodeId: null, streamRunId: null, streamSeq: null))
                continue;

            foreach (FieldMapping mapping in action.SetFields)
            {
                object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null, streamSeq: null);
                item.SetField(mapping.TargetItemFieldName, value);
            }

            updatedItems.Add(item);
        }

        return (action.TargetSlot, updatedItems);
    }

    /// <summary>Sets fields on the items that match, and creates one when none match.</summary>
    /// <remarks>
    /// The created item takes its identifying fields from the match conditions and its values from the set
    /// fields. This is the event-side counterpart of a stream binding's create-if-missing behavior: it lets a
    /// finalizing rule create the item it targets when no live stream did.
    /// </remarks>
    /// <param name="state">The state to write to.</param>
    /// <param name="action">The action to run.</param>
    /// <param name="eventStreamId">The event's stream id.</param>
    /// <param name="envelope">The event being reduced.</param>
    /// <returns>The name of the target slot with the items added, updated, and dropped, or null when the state declares no such slot or the action carries no match conditions.</returns>
    private (string SlotName, List<CollectionItem> AddedItems, List<CollectionItem> UpdatedItems, List<CollectionItem> RemovedItems)? ExecuteUpsert(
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
            if (!FieldValueExtractor.MatchesItem(action.MatchConditions, item, eventStreamId, envelope, streamNodeId: null, streamRunId: null, streamSeq: null))
                continue;

            foreach (FieldMapping mapping in action.SetFields)
            {
                object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null, streamSeq: null);
                item.SetField(mapping.TargetItemFieldName, value);
            }

            updatedItems.Add(item);
        }

        if (updatedItems.Count > 0)
            return (action.TargetSlot, [], updatedItems, []);

        CollectionItem created = new();
        foreach (FieldMapping mapping in action.MatchConditions)
        {
            object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null, streamSeq: null);
            created.SetField(mapping.TargetItemFieldName, value);
        }

        foreach (FieldMapping mapping in action.SetFields)
        {
            object? value = FieldValueExtractor.ExtractValue(mapping, eventStreamId, envelope, streamNodeId: null, streamRunId: null, streamSeq: null);
            created.SetField(mapping.TargetItemFieldName, value);
        }

        // An upsert-created item gets no seq from its mappings, and the timeline orders runs by it. Stamp the envelope's seq, as an appended item would carry it, but never overwrite one a mapping set.
        if (created.GetField("seq") is null && envelope.Seq is not null)
            created.SetField("seq", envelope.Seq.Value.ToString());

        collection.Add(created);

        return (action.TargetSlot, [created], [], TrimToMaxItems(action.TargetSlot, collection));
    }
}
