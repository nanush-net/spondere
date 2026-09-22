namespace Spondere.Client.Projections;

// An action a reducer rule performs when its filter matches an event.
//
// Set:    set a value slot. TargetSlot = slot name. SetFields = one field mapping (the value).
// Append: add an item to a collection slot. TargetSlot = slot name. SetFields = field values for the new item.
// Update: find items in a collection slot matching MatchConditions, set fields from SetFields.
//         TargetSlot = slot name. MatchConditions = conditions to find items. SetFields = fields to update.
internal sealed record RuleAction
{
    public RuleActionType ActionType { get; }

    // Slot name to operate on.
    public string TargetSlot { get; }

    // For Set / Append: field mappings for the value / new item.
    // For Update: field mappings for the update (which fields to set).
    public IReadOnlyList<FieldMapping> SetFields { get; }

    // For Update only: conditions to find matching items in the collection.
    // Each mapping says: item field X must equal value from source Y.
    // All conditions are ANDed. Null for Set / Append.
    public IReadOnlyList<FieldMapping>? MatchConditions { get; }

    public RuleAction(
        RuleActionType actionType,
        string targetSlot,
        IReadOnlyList<FieldMapping> setFields,
        IReadOnlyList<FieldMapping>? matchConditions = null)
    {
        ActionType = actionType;
        TargetSlot = targetSlot;
        SetFields = setFields;
        MatchConditions = matchConditions;
    }
}