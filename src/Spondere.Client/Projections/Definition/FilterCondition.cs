namespace Spondere.Client.Projections;

/// <summary>One filter condition on a reducer rule.</summary>
/// <remarks>
/// Matches a field of the event envelope, or a field of the event's data payload, against a literal value. Every
/// condition on a rule is combined with AND, and a rule with no condition matches every event.
/// </remarks>
internal sealed record FilterCondition
{
    /// <summary>What the condition matches against.</summary>
    public FilterType FilterType { get; }

    /// <summary>The event data field to match.</summary>
    /// <value>Set for a data field condition; null for an envelope field.</value>
    public string? EventDataFieldName { get; }

    /// <summary>The literal value to match.</summary>
    public string Value { get; }

    /// <summary>Creates a filter condition.</summary>
    /// <param name="filterType">What the condition matches against.</param>
    /// <param name="value">The literal value to match.</param>
    /// <param name="eventDataFieldName">The event data field to match, or null for an envelope field.</param>
    public FilterCondition(FilterType filterType, string value, string? eventDataFieldName = null)
    {
        FilterType = filterType;
        Value = value;
        EventDataFieldName = eventDataFieldName;
    }
}
