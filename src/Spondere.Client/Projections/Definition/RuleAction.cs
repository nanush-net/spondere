namespace Spondere.Client.Projections;

/// <summary>The action a reducer rule performs when its filter matches an event.</summary>
/// <remarks>
/// A Set action sets the value slot named by the target, using its one field mapping as the value.
/// An Append action adds an item to the collection slot named by the target, using the set fields as the item's
/// values.
/// An Update action finds the items in the collection slot named by the target that match every match
/// condition, and sets the fields named by the set fields.
/// An Upsert action does the same, and creates the item from the match conditions and the set fields when none
/// match.
/// </remarks>
internal sealed record RuleAction
{
    /// <summary>The kind of action.</summary>
    public RuleActionType ActionType { get; }

    /// <summary>The name of the slot to operate on.</summary>
    public string TargetSlot { get; }

    /// <summary>The fields to set.</summary>
    /// <value>For a set or an append, the value or the new item's fields. For an update or an upsert, the fields to set.</value>
    public IReadOnlyList<FieldMapping> SetFields { get; }

    /// <summary>The conditions that find the items to update.</summary>
    /// <value>For an update or an upsert, one mapping per item field that must equal a value from a source, combined with AND. Null for a set or an append.</value>
    public IReadOnlyList<FieldMapping>? MatchConditions { get; }

    /// <summary>Creates a rule action.</summary>
    /// <param name="actionType">The kind of action.</param>
    /// <param name="targetSlot">Name of the slot to operate on.</param>
    /// <param name="setFields">The fields to set.</param>
    /// <param name="matchConditions">Conditions that find the items to update, or null for a set or an append.</param>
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
