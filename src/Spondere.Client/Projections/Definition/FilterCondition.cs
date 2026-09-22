namespace Spondere.Client.Projections;

// One filter condition on a reducer rule. Matches a field on the event
// envelope or event data against a literal value. All conditions on a rule
// are ANDed. A rule with no conditions matches every event.
//
// FilterType identifies what to match against:
//   EventType      - event envelope type
//   NodeType       - event envelope node_type
//   RunId          - event envelope run_id
//   EventDataField - a field from the event's data payload (uses EventDataFieldName)
internal sealed record FilterCondition
{
    public FilterType FilterType { get; }

    // For EventDataField: which event data field to match. Null for envelope fields.
    public string? EventDataFieldName { get; }

    public string Value { get; }

    public FilterCondition(FilterType filterType, string value, string? eventDataFieldName = null)
    {
        FilterType = filterType;
        Value = value;
        EventDataFieldName = eventDataFieldName;
    }
}