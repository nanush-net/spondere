namespace Spondere.Client.Projections;

/// <summary>The field types projection state supports.</summary>
/// <remarks>
/// Primitives only: projection state carries data, not nested objects. A content array is JSON text naming the
/// content store entries an event carries. A loop context is the event envelope's loop context array, stored so
/// the UI can display and query it.
/// </remarks>
internal enum FieldType
{
    /// <summary>A string value.</summary>
    String,

    /// <summary>A 32-bit integer value.</summary>
    Integer,

    /// <summary>A 64-bit integer value.</summary>
    Long,

    /// <summary>A boolean value.</summary>
    Boolean,

    /// <summary>The event envelope's content array, as JSON text.</summary>
    ContentInfos,

    /// <summary>The event envelope's loop context.</summary>
    LoopContext
}

/// <summary>What a reducer rule does when its filter matches an event.</summary>
/// <remarks>
/// The engine executes the action against the projection state.
/// Set sets a value slot. Append adds an item to a collection slot. Update finds the items in a collection slot
/// that match and sets their fields. Upsert finds matching items and sets their fields, and creates an item
/// from the match conditions and the set fields when none match; it is the event-side counterpart of a stream
/// binding's create-if-missing behavior, which lets a rule create the item it finalizes when no live stream
/// created one.
/// </remarks>
internal enum RuleActionType
{
    /// <summary>Sets a value slot.</summary>
    Set,

    /// <summary>Adds an item to a collection slot.</summary>
    Append,

    /// <summary>Finds matching items in a collection slot and sets their fields.</summary>
    Update,

    /// <summary>Finds matching items and sets their fields, creating the item when none match.</summary>
    Upsert
}

/// <summary>Where a field value comes from when state is populated from an event or a stream.</summary>
/// <remarks>A mapping that names no source takes its value from the literal on the mapping.</remarks>
internal enum ValueSource
{
    /// <summary>A field of the event envelope, such as the node id or the run id.</summary>
    EventEnvelopeField,

    /// <summary>A field of the event's data payload, such as the tool call id or the model.</summary>
    EventDataField,

    /// <summary>The event's whole data payload, as raw JSON text.</summary>
    EventData,

    /// <summary>A field of the content stream's identity, such as the node id or the run id.</summary>
    StreamField,

    /// <summary>The event stream id, as delivered by the bus.</summary>
    EventStreamId
}

/// <summary>What a filter condition matches against on an event.</summary>
internal enum FilterType
{
    /// <summary>The event envelope's type.</summary>
    EventType,

    /// <summary>The event envelope's node type.</summary>
    NodeType,

    /// <summary>The event envelope's run id.</summary>
    RunId,

    /// <summary>A field of the event's data payload, named by the condition's field name.</summary>
    EventDataField,

    /// <summary>A field of the event's data payload contains the condition's value.</summary>
    /// <remarks>An array field matches when it holds the value; a string field matches on equality. The field name is the condition's field name.</remarks>
    EventDataFieldContains,

    /// <summary>A field of the event's data payload does not contain the condition's value.</summary>
    /// <remarks>An absent field matches. An array field matches when no element equals the value; a string field matches on inequality.</remarks>
    EventDataFieldNotContains
}
