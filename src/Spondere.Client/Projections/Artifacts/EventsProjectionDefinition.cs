using Spondere.Abstractions.Projections;

namespace Spondere.Client.Projections;

/// <summary>The events projection: the stream's tape, one item per event.</summary>
/// <remarks>
/// A transparent projection. It filters nothing and interprets nothing: one rule matches every event and appends
/// one item carrying the envelope's identity and the event's payload, so a reader sees the tape as it was written
/// rather than a reduction of it.
/// The payload travels as raw JSON text. A projection that unpacked it would need to know every event type, and
/// the semantic types are the node author's choice, so the text is what lets this projection outlive the set of
/// types it happens to see today.
/// The projection declares no controls and binds no content stream: it is read-only, and the content an event
/// references is resolved on demand by whoever displays it.
/// </remarks>
internal static class EventsProjectionDefinition
{
    /// <summary>The projection's stable identifier.</summary>
    /// <value>The id an archetype names to use the events projection. Never null.</value>
    internal const string ProjectionId = "events";

    /// <summary>The projection's display label.</summary>
    /// <value>Shown wherever the projection is named to the user. Never null.</value>
    internal const string DisplayName = "events";

    /// <summary>The collection slot holding one item per event.</summary>
    private const string EventsSlot = "events";

    /// <summary>How many of the stream's most recent events the slot retains.</summary>
    /// <remarks>
    /// The tape is the source of truth and holds every event; this window bounds the projection's state. A reader
    /// that wants an older event reads the tape.
    /// </remarks>
    private const int EventWindowItems = 200;

    /// <summary>The controls the events projection exposes.</summary>
    /// <value>Empty: the projection is read-only. Never null.</value>
    internal static IReadOnlyList<ProjectionControlDescriptor> Controls { get; } = [];

    /// <summary>Creates the events projection definition for a stream.</summary>
    /// <param name="eventStreamId">Id of the stream the projection subscribes to.</param>
    /// <returns>The definition. Never null.</returns>
    internal static ProjectionDefinition Create(string eventStreamId)
    {
        StateShape shape = new(
            valueSlots: [],
            collectionSlots:
            [
                new CollectionSlot(EventsSlot,
                [
                    new FieldDef("type", FieldType.String),
                    new FieldDef("kind", FieldType.String),
                    new FieldDef("timestamp", FieldType.String),
                    new FieldDef("seq", FieldType.Integer),
                    new FieldDef("node_id", FieldType.String),
                    new FieldDef("node_type", FieldType.String),
                    new FieldDef("run_id", FieldType.String),
                    new FieldDef("loop_context", FieldType.LoopContext),
                    new FieldDef("content_ref", FieldType.ContentRef),
                    new FieldDef("data", FieldType.String),
                ],
                maxItems: EventWindowItems),
            ]);

        // No filters: an empty condition list matches every event, which is how a rule says "every event on the
        // stream". Append order is the order the stream delivered, so the items arrive in tape order on both the
        // rebuild path and the live path.
        List<ReducerRule> rules =
        [
            new ReducerRule(
                filters: [],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: EventsSlot,
                    setFields:
                    [
                        new FieldMapping("type", ValueSource.EventEnvelopeField, sourceFieldName: "type"),
                        new FieldMapping("kind", ValueSource.EventEnvelopeField, sourceFieldName: "kind"),
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("seq", ValueSource.EventEnvelopeField, sourceFieldName: "seq"),
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("node_type", ValueSource.EventEnvelopeField, sourceFieldName: "node_type"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_context", ValueSource.EventEnvelopeField, sourceFieldName: "loop_context"),
                        new FieldMapping("content_ref", ValueSource.EventEnvelopeField, sourceFieldName: "content_ref"),
                        new FieldMapping("data", ValueSource.EventData),
                    ])),
        ];

        return new ProjectionDefinition(
            id: ProjectionId,
            displayName: DisplayName,
            configHash: "events-projection-v1",
            eventStreamIds: [eventStreamId],
            stateShape: shape,
            rules: rules,
            streamBindings: [],
            controls: Controls);
    }
}
