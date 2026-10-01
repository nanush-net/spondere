namespace Spondere.Client.Projections;

// Field types supported in projection state. Primitives only - the projection
// state carries data, not nested objects. content_ref is a string pointing to
// the content store (D-ES-013). loop_context is the event envelope's loop
// context array (D-ES-020), stored for display/query.
internal enum FieldType
{
    String,
    Integer,
    Long,
    Boolean,
    ContentRef,
    LoopContext
}

// What a reducer rule does when its filter matches an event. The engine
// executes the action against the projection state. (D-ES-017 layer 1)
//
// Actions:
//   Set    - set a value slot
//   Append - add an item to a collection slot with field values from the event
//   Update - find items in a collection slot matching conditions, set fields
//   Upsert - find items matching conditions, set fields; if none match, create
//            the item from the match conditions plus the set fields. The event
//            side of the stream binding's GetOrCreate semantics - lets a rule
//            (e.g. ThinkingCompleted) create the item it finalizes when no live
//            stream created one (rebuild, or reasoning that never streamed).
//
// Future action types (not implemented in alpha):
//   Increment       - increment a value slot by a value from the event
//   AppendToSeries  - append a timestamped value to a time-series collection
internal enum RuleActionType
{
    Set,
    Append,
    Update,
    Upsert
}

// Where a field value comes from when populating state from an event or stream.
//   EventEnvelopeField - a field from the event envelope (node_id, run_id, etc.)
//   EventDataField     - a field from the event's data payload (content_ref, model, etc.)
//   StreamField        - a field from the content stream identity (node_id, run_id)
//   EventStreamId      - the event stream id from the bus delivery
// If none specified, the value is a literal defined in the definition.
internal enum ValueSource
{
    EventEnvelopeField,
    EventDataField,
    StreamField,
    EventStreamId
}

// What a filter condition matches against on an event.
//   EventType      - match event envelope type (e.g., "Spondere.InferenceCompleted")
//   NodeType       - match event envelope node_type (e.g., "Spondere.LLM")
//   RunId          - match event envelope run_id
//   EventDataField - match a field from the event's data payload (uses EventDataFieldName)
internal enum FilterType
{
    EventType,
    NodeType,
    RunId,
    EventDataField
}