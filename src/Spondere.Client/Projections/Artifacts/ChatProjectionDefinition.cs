using Spondere.Core.Events;

namespace Spondere.Client.Projections;

// Chat projection definition - the reference artifact. Hand-written for alpha;
// future projections are authored in the UI. This is data, not code: the
// ProjectionEngine interprets it. (D-ES-017, D-ES-026, D-ES-027)
//
// Slots:
//   run_status: ValueSlot (string)
//   user_messages: CollectionSlot (content_ref, node_id, run_id)
//   assistant_messages: CollectionSlot (content_ref, node_id, run_id, status, live_content)
//   thinking_traces: CollectionSlot (content_ref, node_id, run_id, status, live_content)
//
// Rules:
//   1. RunStarted -> Set run_status = "Running"
//   2. RunCompleted -> Set run_status = "Completed"
//   3. RunAborted -> Set run_status = "Aborted"
//   4. UserInputReceived -> Append user_messages
//   5. InferenceStarted (LLM) -> Append assistant_messages (Streaming)
//   6. InferenceCompleted (LLM) -> Update assistant_messages where node_id+run_id+Streaming -> Final, content_ref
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
                    new FieldDef("content_ref", FieldType.ContentRef),
                    new FieldDef("node_id", FieldType.String),
                    new FieldDef("run_id", FieldType.String),
                ]),
                new CollectionSlot("assistant_messages",
                [
                    new FieldDef("content_ref", FieldType.ContentRef),
                    new FieldDef("node_id", FieldType.String),
                    new FieldDef("run_id", FieldType.String),
                    new FieldDef("status", FieldType.String),
                    new FieldDef("live_content", FieldType.String),
                ]),
                new CollectionSlot("thinking_traces",
                [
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
                filters: [new FilterCondition(FilterType.EventType, "Spondere.UserInputReceived")],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: "user_messages",
                    setFields:
                    [
                        new FieldMapping("content_ref", ValueSource.EventDataField, sourceFieldName: "content_ref"),
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                    ])),

            // InferenceStarted (LLM) -> append assistant message (Streaming)
            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, "Spondere.InferenceStarted"),
                    new FilterCondition(FilterType.NodeType, "Spondere.LLM"),
                ],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: "assistant_messages",
                    setFields:
                    [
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
                    new FilterCondition(FilterType.EventType, "Spondere.InferenceCompleted"),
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