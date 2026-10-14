using Spondere.Abstractions.Events;
using Spondere.Core.Events;

namespace Spondere.Client.Projections;

// Chat projection definition - the reference artifact. Hand-written for alpha;
// future projections are authored in the UI. This is data, not code: the
// ProjectionEngine interprets it. (D-ES-017, D-ES-026, D-ES-027)
//
// Slots:
//   run_status: ValueSlot (string)
//   user_messages: CollectionSlot (seq, timestamp, content_ref, node_id, run_id)
//   assistant_messages: CollectionSlot (seq, timestamp, content_ref, node_id, run_id, status, live_content)
//   thinking_traces: CollectionSlot (seq, timestamp, content_ref, node_id, run_id, status, live_content)
//
// Rules:
//   1. RunStarted -> Set run_status = "Running"
//   2. RunCompleted -> Set run_status = "Completed"
//   3. RunAborted -> Set run_status = "Aborted"
//   4. UserInputReceived -> Append user_messages
//   5. InferenceStarted (LLM) -> Append assistant_messages (Streaming)
//   6. ThinkingStarted (LLM) -> Append thinking_traces (Streaming)
//   7. InferenceCompleted (LLM) -> Update assistant_messages where node_id+run_id+Streaming -> Final, content_ref
//   8. RunAborted -> Update streaming assistant_messages/thinking_traces -> Aborted
//   9. NodeCompleted (LLM, failed) -> Update streaming assistant_messages/thinking_traces -> Failed
//  10. ThinkingCompleted (LLM) -> Upsert thinking_traces where node_id+run_id -> Final, content_ref
//  11. InferencePartial (LLM) -> Update assistant_messages where node_id+run_id+Streaming -> content_ref
//  12. ThinkingPartial (LLM) -> Upsert thinking_traces where node_id+run_id -> Streaming, content_ref
//
// Rules 7 and 8 close out messages left Streaming when no InferenceCompleted
// arrives: a user STOP aborts the run, and a failed inference returns without
// completing. Without them the message status sticks at Streaming and the UI
// streaming dot never clears.
//
// Rules 9 and 11 are Upsert (match-or-create): a thinking trace item is created
// live by the stream binder, but a rebuild has no live stream - Upsert lets the
// rule create the item from the durable event. Rules 10 and 11 attach the
// partial content persisted when a run aborts or fails mid-inference, so the
// text survives a restart.
//
// Stream bindings (GetOrCreate):
//   response channel -> assistant_messages.live_content (match: node_id, run_id, Streaming)
//   thinking channel -> thinking_traces.live_content (match: node_id, run_id, Streaming; create if missing)
internal static class ChatProjectionDefinition
{
    internal static ProjectionDefinition Create(string eventStreamId)
    {
        StateShape shape = new(
            valueSlots:
            [
                new ValueSlot("run_status", FieldType.String),
            ],
            collectionSlots:
            [
                new CollectionSlot("user_messages",
                [
                    new FieldDef("seq", FieldType.Integer),
                    new FieldDef("timestamp", FieldType.String),
                    new FieldDef("content_ref", FieldType.ContentRef),
                    new FieldDef("node_id", FieldType.String),
                    new FieldDef("run_id", FieldType.String),
                ]),
                new CollectionSlot("assistant_messages",
                [
                    new FieldDef("seq", FieldType.Integer),
                    new FieldDef("timestamp", FieldType.String),
                    new FieldDef("content_ref", FieldType.ContentRef),
                    new FieldDef("node_id", FieldType.String),
                    new FieldDef("run_id", FieldType.String),
                    new FieldDef("status", FieldType.String),
                    new FieldDef("live_content", FieldType.String),
                ]),
                new CollectionSlot("thinking_traces",
                [
                    new FieldDef("seq", FieldType.Integer),
                    new FieldDef("timestamp", FieldType.String),
                    new FieldDef("content_ref", FieldType.ContentRef),
                    new FieldDef("node_id", FieldType.String),
                    new FieldDef("run_id", FieldType.String),
                    new FieldDef("status", FieldType.String),
                    new FieldDef("live_content", FieldType.String),
                ]),
            ]);

        List<ReducerRule> rules =
        [
            // RunStarted -> run_status = "Running"
            new ReducerRule(
                filters: [new FilterCondition(FilterType.EventType, StructuralEventTypes.RunStarted)],
                action: new RuleAction(
                    RuleActionType.Set,
                    targetSlot: "run_status",
                    setFields: [new FieldMapping("run_status", literalValue: "Running")])),

            // RunCompleted -> run_status = "Completed"
            new ReducerRule(
                filters: [new FilterCondition(FilterType.EventType, StructuralEventTypes.RunCompleted)],
                action: new RuleAction(
                    RuleActionType.Set,
                    targetSlot: "run_status",
                    setFields: [new FieldMapping("run_status", literalValue: "Completed")])),

            // RunAborted -> run_status = "Aborted"
            new ReducerRule(
                filters: [new FilterCondition(FilterType.EventType, StructuralEventTypes.RunAborted)],
                action: new RuleAction(
                    RuleActionType.Set,
                    targetSlot: "run_status",
                    setFields: [new FieldMapping("run_status", literalValue: "Aborted")])),

            // UserInputReceived -> append user message
            new ReducerRule(
                filters: [new FilterCondition(FilterType.EventType, SemanticEventTypes.UserInputReceived)],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: "user_messages",
                    setFields:
                    [
                        new FieldMapping("seq", ValueSource.EventEnvelopeField, sourceFieldName: "seq"),
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("content_ref", ValueSource.EventDataField, sourceFieldName: "content_ref"),
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                    ])),

            // InferenceStarted (LLM) -> append assistant message (Streaming)
            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferenceStarted),
                    new FilterCondition(FilterType.NodeType, "Spondere.LLM"),
                ],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: "assistant_messages",
                    setFields:
                    [
                        new FieldMapping("seq", ValueSource.EventEnvelopeField, sourceFieldName: "seq"),
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("content_ref", literalValue: null),
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Streaming"),
                        new FieldMapping("live_content", literalValue: ""),
                    ])),

            // ThinkingStarted (LLM) -> append thinking trace (Streaming)
            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.ThinkingStarted),
                    new FilterCondition(FilterType.NodeType, "Spondere.LLM"),
                ],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: "thinking_traces",
                    setFields:
                    [
                        new FieldMapping("seq", ValueSource.EventEnvelopeField, sourceFieldName: "seq"),
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("content_ref", literalValue: null),
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Streaming"),
                        new FieldMapping("live_content", literalValue: ""),
                    ])),

            // InferenceCompleted (LLM) -> update matching assistant message to Final
            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferenceCompleted),
                    new FilterCondition(FilterType.NodeType, "Spondere.LLM"),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Final"),
                        new FieldMapping("content_ref", ValueSource.EventDataField, sourceFieldName: "content_ref"),
                        new FieldMapping("live_content", literalValue: ""),
                    ])),

            // RunAborted -> close streaming assistant messages
            new ReducerRule(
                filters: [new FilterCondition(FilterType.EventType, StructuralEventTypes.RunAborted)],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Aborted"),
                    ])),

            // RunAborted -> close streaming thinking traces
            new ReducerRule(
                filters: [new FilterCondition(FilterType.EventType, StructuralEventTypes.RunAborted)],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "thinking_traces",
                    matchConditions:
                    [
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Aborted"),
                    ])),

            // NodeCompleted (LLM, failed) -> close streaming assistant messages
            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, StructuralEventTypes.NodeCompleted),
                    new FilterCondition(FilterType.NodeType, "Spondere.LLM"),
                    new FilterCondition(FilterType.EventDataField, "failed", eventDataFieldName: "status"),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Failed"),
                    ])),

            // NodeCompleted (LLM, failed) -> close streaming thinking traces
            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, StructuralEventTypes.NodeCompleted),
                    new FilterCondition(FilterType.NodeType, "Spondere.LLM"),
                    new FilterCondition(FilterType.EventDataField, "failed", eventDataFieldName: "status"),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "thinking_traces",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Failed"),
                    ])),

            // ThinkingCompleted (LLM) -> finalize the thinking trace. Upsert:
            // the trace item is created by the live stream binder (GetOrCreate),
            // which does not run on rebuild - so on a rebuild this rule must
            // create the item it finalizes (match on node_id+run_id only).
            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.ThinkingCompleted),
                    new FilterCondition(FilterType.NodeType, "Spondere.LLM"),
                ],
                action: new RuleAction(
                    RuleActionType.Upsert,
                    targetSlot: "thinking_traces",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Final"),
                        new FieldMapping("content_ref", ValueSource.EventDataField, sourceFieldName: "content_ref"),
                    ])),

            // InferencePartial (LLM) -> attach partial response content. Emitted
            // when a run aborts or fails mid-inference; the message item already
            // exists (InferenceStarted), so the content_ref lands on it before the
            // abort/failed status rules run.
            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferencePartial),
                    new FilterCondition(FilterType.NodeType, "Spondere.LLM"),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("content_ref", ValueSource.EventDataField, sourceFieldName: "content_ref"),
                    ])),

            // ThinkingPartial (LLM) -> attach partial thinking content. Upsert:
            // on rebuild no stream created the item, so this creates it (Streaming)
            // with the content_ref; the abort/failed status rules then finalize it.
            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.ThinkingPartial),
                    new FilterCondition(FilterType.NodeType, "Spondere.LLM"),
                ],
                action: new RuleAction(
                    RuleActionType.Upsert,
                    targetSlot: "thinking_traces",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Streaming"),
                        new FieldMapping("content_ref", ValueSource.EventDataField, sourceFieldName: "content_ref"),
                    ])),
        ];

        List<StreamBinding> streamBindings =
        [
            // response channel -> assistant_messages.live_content (GetOrCreate)
            new StreamBinding(
                channelKind: "response",
                targetSlot: "assistant_messages",
                contentItemField: "live_content",
                nodeTypeFilter: "Spondere.LLM",
                matchConditions:
                [
                    new FieldMapping("node_id", ValueSource.StreamField, sourceFieldName: "node_id"),
                    new FieldMapping("run_id", ValueSource.StreamField, sourceFieldName: "run_id"),
                    new FieldMapping("status", literalValue: "Streaming"),
                ],
                createFields:
                [
                    new FieldMapping("node_id", ValueSource.StreamField, sourceFieldName: "node_id"),
                    new FieldMapping("run_id", ValueSource.StreamField, sourceFieldName: "run_id"),
                    new FieldMapping("status", literalValue: "Streaming"),
                    new FieldMapping("live_content", literalValue: ""),
                ]),

            // thinking channel -> thinking_traces.live_content (GetOrCreate)
            new StreamBinding(
                channelKind: "thinking",
                targetSlot: "thinking_traces",
                contentItemField: "live_content",
                nodeTypeFilter: "Spondere.LLM",
                matchConditions:
                [
                    new FieldMapping("node_id", ValueSource.StreamField, sourceFieldName: "node_id"),
                    new FieldMapping("run_id", ValueSource.StreamField, sourceFieldName: "run_id"),
                    new FieldMapping("status", literalValue: "Streaming"),
                ],
                createFields:
                [
                    new FieldMapping("node_id", ValueSource.StreamField, sourceFieldName: "node_id"),
                    new FieldMapping("run_id", ValueSource.StreamField, sourceFieldName: "run_id"),
                    new FieldMapping("status", literalValue: "Streaming"),
                    new FieldMapping("live_content", literalValue: ""),
                ]),
        ];

        return new ProjectionDefinition(
            name: "chat",
            configHash: "chat-projection-v1",
            eventStreamIds: [eventStreamId],
            stateShape: shape,
            rules: rules,
            streamBindings: streamBindings);
    }
}
