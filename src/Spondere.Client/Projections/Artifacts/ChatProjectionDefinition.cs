using Spondere.Abstractions.Events;
using Spondere.Abstractions.Projections;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client.Projections;

/// <summary>The chat projection: the reference projection definition.</summary>
/// <remarks>
/// Hand-written for the first release; later projections are authored in the UI. This is data, not code: the
/// projection engine interprets it.
/// The state holds a run status, the user messages, the assistant messages, the thinking traces, and the tool
/// calls. Each message, trace, and tool call carries its sequence, its timestamp, its content array, its
/// node and run, its status, the loop iteration it belongs to, and - for messages and traces - the live content
/// accumulated from the stream. A tool call carries the request's content array and the result's content array
/// separately.
/// Events tagged "compaction" belong to a compaction pass, not to the user-visible main path. Rules for
/// compaction-tagged events maintain the compaction chip: one assistant-message item per pass, marked with the
/// compaction kind, holding the pass's summary content. The pass's thinking traces and tool calls are created
/// with the same kind, so the renderer can fold them into the chip. Rules for the untagged path ignore
/// compaction-tagged events, and events with any other tag render as ordinary events.
/// An instruction event tagged "nudge" opens a nudge chip: one assistant-message item marked with the nudge
/// kind, holding the instruction's content. Instruction events without the tag produce no item.
/// The rules set the run status from the run lifecycle events, append a message or trace when one starts, and
/// settle it when it completes. The rules that settle a message also cover the paths where no completion arrives:
/// a user stop aborts the run, and a failed inference returns without completing. Without them a message stays
/// Streaming and the UI never clears its streaming indicator. A separate rule copies the per-call token usage
/// from the completion event onto the message, matching without a status filter so it reaches messages already
/// finalized by the content rule.
/// The rules that finalize a thinking trace create the trace when none exists, because the live stream creates
/// the trace but a rebuild has no live stream. The rules that attach partial content carry the content persisted
/// when a run aborts or fails mid-inference, so the text survives a restart.
/// The stream bindings attach the response channel to the assistant message and the thinking channel to the
/// thinking trace, creating the target when it is missing.
/// </remarks>
internal static class ChatProjectionDefinition
{
    /// <summary>The projection's stable identifier.</summary>
    /// <value>The id an archetype names to use the chat projection. Never null.</value>
    internal const string ProjectionId = "chat";

    /// <summary>The projection's display label.</summary>
    /// <value>Shown wherever the projection is named to the user. Never null.</value>
    internal const string DisplayName = "chat";

    /// <summary>The controls the chat projection exposes.</summary>
    /// <value>One message input that produces a string payload. Never null.</value>
    internal static IReadOnlyList<ProjectionControlDescriptor> Controls { get; } =
    [
        new()
        {
            Id = "message-input",
            Kind = ControlKinds.TextInput,
            PayloadTypeName = typeof(StringValue).Name,
            TriggerKey = "message-input"
        }
    ];

    // The pass carries the "compaction" tag on every event. The main-path rules ignore compaction-tagged
    // events, and the compaction rules match only those events. Events with any other tag render as ordinary events.
    private const string CompactionTag = "compaction";

    // An instruction tagged "nudge" renders as a nudge chip, the compaction chip's collapsible-sibling shape.
    private const string NudgeTag = "nudge";

    private static FilterCondition HasCompactionTag() =>
        new(FilterType.EventDataFieldContains, CompactionTag, eventDataFieldName: EventDataFields.Tags);

    private static FilterCondition LacksCompactionTag() =>
        new(FilterType.EventDataFieldNotContains, CompactionTag, eventDataFieldName: EventDataFields.Tags);

    private static FilterCondition HasNudgeTag() =>
        new(FilterType.EventDataFieldContains, NudgeTag, eventDataFieldName: EventDataFields.Tags);

    /// <summary>Creates the chat projection definition for a stream.</summary>
    /// <param name="eventStreamId">Id of the stream the projection subscribes to.</param>
    /// <returns>The definition. Never null.</returns>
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
                    new FieldDef("content_infos", FieldType.ContentInfos),
                    new FieldDef("node_id", FieldType.String),
                    new FieldDef("run_id", FieldType.String),
                ]),
                new CollectionSlot("assistant_messages",
                [
                    new FieldDef("seq", FieldType.Integer),
                    new FieldDef("timestamp", FieldType.String),
                    new FieldDef("content_infos", FieldType.ContentInfos),
                    new FieldDef("node_id", FieldType.String),
                    new FieldDef("run_id", FieldType.String),
                    new FieldDef("status", FieldType.String),
                    new FieldDef("live_content", FieldType.String),
                    new FieldDef("loop_iteration", FieldType.Integer),
                    new FieldDef("input_tokens", FieldType.Integer),
                    new FieldDef("output_tokens", FieldType.Integer),
                    new FieldDef("cached_input_tokens", FieldType.Integer),
                    new FieldDef("kind", FieldType.String),
                ]),
                new CollectionSlot("thinking_traces",
                [
                    new FieldDef("seq", FieldType.Integer),
                    new FieldDef("timestamp", FieldType.String),
                    new FieldDef("content_infos", FieldType.ContentInfos),
                    new FieldDef("node_id", FieldType.String),
                    new FieldDef("run_id", FieldType.String),
                    new FieldDef("status", FieldType.String),
                    new FieldDef("live_content", FieldType.String),
                    new FieldDef("loop_iteration", FieldType.Integer),
                    new FieldDef("kind", FieldType.String),
                ]),
                new CollectionSlot("tool_calls",
                [
                    new FieldDef("seq", FieldType.Integer),
                    new FieldDef("timestamp", FieldType.String),
                    new FieldDef("node_id", FieldType.String),
                    new FieldDef("run_id", FieldType.String),
                    new FieldDef("tool_call_id", FieldType.String),
                    new FieldDef("tool_name", FieldType.String),
                    new FieldDef("outcome", FieldType.String),
                    new FieldDef("status", FieldType.String),
                    new FieldDef("request_content_infos", FieldType.ContentInfos),
                    new FieldDef("result_content_infos", FieldType.ContentInfos),
                    new FieldDef("loop_iteration", FieldType.Integer),
                    new FieldDef("kind", FieldType.String),
                ]),
            ]);

        List<ReducerRule> rules =
        [
            new ReducerRule(
                filters: [new FilterCondition(FilterType.EventType, StructuralEventTypes.RunStarted)],
                action: new RuleAction(
                    RuleActionType.Set,
                    targetSlot: "run_status",
                    setFields: [new FieldMapping("run_status", literalValue: "Running")])),

            new ReducerRule(
                filters: [new FilterCondition(FilterType.EventType, StructuralEventTypes.RunCompleted)],
                action: new RuleAction(
                    RuleActionType.Set,
                    targetSlot: "run_status",
                    setFields: [new FieldMapping("run_status", literalValue: "Completed")])),

            new ReducerRule(
                filters: [new FilterCondition(FilterType.EventType, StructuralEventTypes.RunAborted)],
                action: new RuleAction(
                    RuleActionType.Set,
                    targetSlot: "run_status",
                    setFields: [new FieldMapping("run_status", literalValue: "Aborted")])),

            new ReducerRule(
                filters: [new FilterCondition(FilterType.EventType, SemanticEventTypes.TriggerInputReceived)],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: "user_messages",
                    setFields:
                    [
                        new FieldMapping("seq", ValueSource.EventEnvelopeField, sourceFieldName: "seq"),
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferenceStarted),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    LacksCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: "assistant_messages",
                    setFields:
                    [
                        new FieldMapping("seq", ValueSource.EventEnvelopeField, sourceFieldName: "seq"),
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("content_infos", literalValue: null),
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Streaming"),
                        new FieldMapping("live_content", literalValue: ""),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferenceContent),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    LacksCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Upsert,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Final"),
                        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferenceCompleted),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    LacksCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Final"),
                        new FieldMapping("live_content", literalValue: ""),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferenceCompleted),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    LacksCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                    ],
                    setFields:
                    [
                        new FieldMapping("input_tokens", ValueSource.EventDataField, sourceFieldName: EventDataFields.InputTokens),
                        new FieldMapping("output_tokens", ValueSource.EventDataField, sourceFieldName: EventDataFields.OutputTokens),
                        new FieldMapping("cached_input_tokens", ValueSource.EventDataField, sourceFieldName: EventDataFields.CachedInputTokens),
                    ])),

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

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.ToolCallRequested),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    LacksCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: "tool_calls",
                    setFields:
                    [
                        new FieldMapping("seq", ValueSource.EventEnvelopeField, sourceFieldName: "seq"),
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("tool_call_id", ValueSource.EventDataField, sourceFieldName: "tool_call_id"),
                        new FieldMapping("tool_name", ValueSource.EventDataField, sourceFieldName: "tool_name"),
                        new FieldMapping("status", literalValue: "Running"),
                        new FieldMapping("request_content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.ToolCallCompleted),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "tool_calls",
                    matchConditions:
                    [
                        new FieldMapping("tool_call_id", ValueSource.EventDataField, sourceFieldName: "tool_call_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                    ],
                    setFields:
                    [
                        new FieldMapping("outcome", ValueSource.EventDataField, sourceFieldName: "outcome"),
                        new FieldMapping("result_content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                        new FieldMapping("status", literalValue: "Completed"),
                    ])),

            new ReducerRule(
                filters: [new FilterCondition(FilterType.EventType, StructuralEventTypes.RunAborted)],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "tool_calls",
                    matchConditions:
                    [
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Running"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Aborted"),
                    ])),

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

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, StructuralEventTypes.NodeCompleted),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    new FilterCondition(FilterType.EventDataField, "failed", eventDataFieldName: EventDataFields.Status),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Failed"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, StructuralEventTypes.NodeCompleted),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    new FilterCondition(FilterType.EventDataField, "failed", eventDataFieldName: EventDataFields.Status),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "thinking_traces",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Failed"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.ThinkingContent),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    LacksCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Upsert,
                    targetSlot: "thinking_traces",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("status", literalValue: "Final"),
                        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferencePartial),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    LacksCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.ThinkingPartial),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    LacksCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Upsert,
                    targetSlot: "thinking_traces",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Streaming"),
                        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                    ])),

            // Compaction-tagged events: the pass. One assistant-message item per pass, opened here, marked
            // kind = compaction. The response stream binding fills its live_content as tokens flow. Thinking
            // traces and tool calls from the pass carry the same kind, so the renderer folds them into the chip.
            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferenceStarted),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    HasCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Upsert,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("status", literalValue: "Streaming"),
                        new FieldMapping("kind", literalValue: "compaction"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferenceContent),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    HasCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Upsert,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Final"),
                        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                        new FieldMapping("kind", literalValue: "compaction"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferencePartial),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    HasCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InferenceCompleted),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    HasCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Update,
                    targetSlot: "assistant_messages",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Final"),
                        new FieldMapping("live_content", literalValue: ""),
                        new FieldMapping("kind", literalValue: "compaction"),
                        new FieldMapping("input_tokens", ValueSource.EventDataField, sourceFieldName: EventDataFields.InputTokens),
                        new FieldMapping("output_tokens", ValueSource.EventDataField, sourceFieldName: EventDataFields.OutputTokens),
                        new FieldMapping("cached_input_tokens", ValueSource.EventDataField, sourceFieldName: EventDataFields.CachedInputTokens),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.ThinkingContent),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    HasCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Upsert,
                    targetSlot: "thinking_traces",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("status", literalValue: "Final"),
                        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                        new FieldMapping("kind", literalValue: "compaction"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.ThinkingPartial),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    HasCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Upsert,
                    targetSlot: "thinking_traces",
                    matchConditions:
                    [
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("status", literalValue: "Streaming"),
                    ],
                    setFields:
                    [
                        new FieldMapping("status", literalValue: "Streaming"),
                        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                        new FieldMapping("kind", literalValue: "compaction"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.ToolCallRequested),
                    new FilterCondition(FilterType.NodeType, "LlmNode"),
                    HasCompactionTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: "tool_calls",
                    setFields:
                    [
                        new FieldMapping("seq", ValueSource.EventEnvelopeField, sourceFieldName: "seq"),
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("tool_call_id", ValueSource.EventDataField, sourceFieldName: "tool_call_id"),
                        new FieldMapping("tool_name", ValueSource.EventDataField, sourceFieldName: "tool_name"),
                        new FieldMapping("status", literalValue: "Running"),
                        new FieldMapping("request_content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("kind", literalValue: "compaction"),
                    ])),
            // Instruction events tagged "nudge": one assistant-message item per instruction, marked
            // kind = nudge, rendered as a nudge chip. Two rules because the event filter matches one type each.
            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.InstructionInserted),
                    HasNudgeTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: "assistant_messages",
                    setFields:
                    [
                        new FieldMapping("seq", ValueSource.EventEnvelopeField, sourceFieldName: "seq"),
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Final"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("kind", literalValue: "nudge"),
                    ])),

            new ReducerRule(
                filters:
                [
                    new FilterCondition(FilterType.EventType, SemanticEventTypes.EphemeralInstructionInserted),
                    HasNudgeTag(),
                ],
                action: new RuleAction(
                    RuleActionType.Append,
                    targetSlot: "assistant_messages",
                    setFields:
                    [
                        new FieldMapping("seq", ValueSource.EventEnvelopeField, sourceFieldName: "seq"),
                        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
                        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
                        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
                        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
                        new FieldMapping("status", literalValue: "Final"),
                        new FieldMapping("loop_iteration", ValueSource.EventEnvelopeField, sourceFieldName: "loop_iteration"),
                        new FieldMapping("kind", literalValue: "nudge"),
                    ])),
        ];

        List<StreamBinding> streamBindings =
        [
            new StreamBinding(
                channelKind: "response",
                targetSlot: "assistant_messages",
                contentItemField: "live_content",
                nodeTypeFilter: "LlmNode",
                matchConditions:
                [
                    new FieldMapping("node_id", ValueSource.StreamField, sourceFieldName: "node_id"),
                    new FieldMapping("run_id", ValueSource.StreamField, sourceFieldName: "run_id"),
                    new FieldMapping("loop_iteration", ValueSource.StreamField, sourceFieldName: "loop_iteration"),
                    new FieldMapping("status", literalValue: "Streaming"),
                ],
                createFields:
                [
                    new FieldMapping("seq", ValueSource.StreamField, sourceFieldName: "seq"),
                    new FieldMapping("node_id", ValueSource.StreamField, sourceFieldName: "node_id"),
                    new FieldMapping("run_id", ValueSource.StreamField, sourceFieldName: "run_id"),
                    new FieldMapping("status", literalValue: "Streaming"),
                    new FieldMapping("live_content", literalValue: ""),
                    new FieldMapping("loop_iteration", ValueSource.StreamField, sourceFieldName: "loop_iteration"),
                ]),

            new StreamBinding(
                channelKind: "thinking",
                targetSlot: "thinking_traces",
                contentItemField: "live_content",
                nodeTypeFilter: "LlmNode",
                matchConditions:
                [
                    new FieldMapping("node_id", ValueSource.StreamField, sourceFieldName: "node_id"),
                    new FieldMapping("run_id", ValueSource.StreamField, sourceFieldName: "run_id"),
                    new FieldMapping("loop_iteration", ValueSource.StreamField, sourceFieldName: "loop_iteration"),
                    new FieldMapping("status", literalValue: "Streaming"),
                ],
                createFields:
                [
                    new FieldMapping("seq", ValueSource.StreamField, sourceFieldName: "seq"),
                    new FieldMapping("node_id", ValueSource.StreamField, sourceFieldName: "node_id"),
                    new FieldMapping("run_id", ValueSource.StreamField, sourceFieldName: "run_id"),
                    new FieldMapping("status", literalValue: "Streaming"),
                    new FieldMapping("live_content", literalValue: ""),
                    new FieldMapping("loop_iteration", ValueSource.StreamField, sourceFieldName: "loop_iteration"),
                ]),
        ];

        return new ProjectionDefinition(
            id: ProjectionId,
            displayName: DisplayName,
            configHash: "chat-projection-v10",
            eventStreamIds: [eventStreamId],
            stateShape: shape,
            rules: rules,
            streamBindings: streamBindings,
            controls: Controls);
    }
}
