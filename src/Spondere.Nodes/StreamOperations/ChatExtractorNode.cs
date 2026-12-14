using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Triggers;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Reads the Event Stream and produces the conversation's Llm Context window.</summary>
/// <remarks>
/// When the <c>stamp_seqs</c> flag is set, each item's content text carries a <c>[seq: N]</c> prefix so the model
/// can target items by seq.
/// Maps the conversation's content-bearing events onto the conventional item types an adapter understands:
/// user_input, assistant_response, and thinking. The node reads the Event Stream and ignores the content
/// on the activation port, which carries activation only.
/// Tool call and tool result items carry their structured fields in the item's properties bag, so an
/// adapter can rebuild the provider's tool-calling shape.
/// ContentSuperseded events are applied as commands during the walk; the walk itself is <see cref="SupersedeWalk"/>.
/// A supersede operation the walk cannot apply is skipped and recorded on the tape as a
/// <see cref="SemanticEventTypes.ContextExtractionIssue"/> event; the walk continues.
/// When a truncation config is wired, the built window is trimmed after the walk as a view-time filter;
/// the trim writes no content to the tape, only an optional <see cref="SemanticEventTypes.ContextTruncated"/>
/// event carrying what was dropped. See <see cref="TruncationTrimmer"/>.
/// </remarks>
public sealed class ChatExtractorNode : EventStreamReaderNode
{
    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        tooltip: "The activation that starts the read of the Event Stream");

    /// <summary>The input port controlling whether thinking items enter the context window.</summary>
    public static readonly InputPort<BoolFlag> IncludeThinking = new("include_thinking",
        required: false,
        tooltip: "Whether the conversation's thinking items enter the context window; defaults to true");

    /// <summary>The input port controlling whether tool call items enter the context window.</summary>
    public static readonly InputPort<BoolFlag> IncludeToolCalls = new("include_tool_calls",
        required: false,
        tooltip: "Whether the conversation's tool call and tool result items enter the context window; defaults to true");

    /// <summary>The input port carrying the truncation settings applied to the built context window.</summary>
    public static readonly InputPort<TruncationConfig> TruncationConfig = new("truncation_config",
        required: false,
        tooltip: "remove old content and images from the context window. When unset, no truncation is applied");

    /// <summary>The input port controlling whether each item's content text carries a seq marker.</summary>
    public static readonly InputPort<BoolFlag> StampSeqs = new("stamp_seqs",
        required: false,
        tooltip: "Prepend a [seq: N] marker to each item's content text, used for agent managed compaction and when the model needs to know the event seq");

    /// <summary>The output port carrying the produced context window.</summary>
    public static readonly OutputPort<LlmContext> Context = new("context",
        tooltip: "The conversation's Llm Context window, grouped into runs and ordered by sequence");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares five input ports, one output port, and the stream-access capability. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Stream Operations",
        Description: "Reads the Event Stream and produces the Llm Context window.",
        InputPorts: [Activation.ToDescriptor(), IncludeThinking.ToDescriptor(), IncludeToolCalls.ToDescriptor(), TruncationConfig.ToDescriptor(), StampSeqs.ToDescriptor()],
        OutputPorts: [Context.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>(),
        EmittedEvents:
        [
            SemanticEventTypes.Describe(SemanticEventTypes.ContextExtractionIssue),
            SemanticEventTypes.Describe(SemanticEventTypes.ContextTruncated)
        ]);

    /// <summary>The node author's default values for the inclusion flags and the stamp flag.</summary>
    /// <value>The inclusion flags default to true, so an unset flag keeps its item type; the stamp flag defaults to false, so items carry no marker unless asked. The input reader applies the defaults; the node never passes them.</value>
    public override NodeDefaults? Defaults { get; } = NodeDefaults.Create()
        .SetDefault(IncludeThinking, new BoolFlag { Value = true })
        .SetDefault(IncludeToolCalls, new BoolFlag { Value = true })
        .SetDefault(StampSeqs, new BoolFlag { Value = false })
        .Build();

    /// <summary>Selects the event types to read from the conversation.</summary>
    /// <remarks>
    /// Always reads user input, settled response content, partial inference, ContentSuperseded, and InferenceCompleted. Thinking events are added when
    /// the thinking flag is set; tool call and tool result events are added when the tool flag is set. InferenceCompleted
    /// feeds per-run token estimation for truncation; it maps to no context item.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the inclusion flags.</param>
    /// <param name="filter">The populated filter.</param>
    /// <returns>Null when the filter is populated, or a failed result when an inclusion flag cannot be read.</returns>
    protected override NodeResult? TryBuildReadFilter(INodeContext context, out EventFilter filter)
    {
        var inputReader = this.ReadInputs(context)
            .GetFirst(IncludeThinking, out BoolFlag includeThinking)
            .GetFirst(IncludeToolCalls, out BoolFlag includeToolCalls);

        if (inputReader.Fail is { } fail)
        {
            filter = null!;
            return fail;
        }

        List<string> eventTypes =
        [
            SemanticEventTypes.TriggerInputReceived,
            SemanticEventTypes.InferenceContent,
            SemanticEventTypes.InferencePartial,
            SemanticEventTypes.ContentSuperseded,
            SemanticEventTypes.InferenceCompleted
        ];

        if (includeThinking.Value)
        {
            eventTypes.Add(SemanticEventTypes.ThinkingContent);
            eventTypes.Add(SemanticEventTypes.ThinkingPartial);
        }

        if (includeToolCalls.Value)
        {
            eventTypes.Add(SemanticEventTypes.ToolCallRequested);
            eventTypes.Add(SemanticEventTypes.ToolCallCompleted);
        }

        filter = new EventFilter { EventTypes = eventTypes };
        return null;
    }

    /// <summary>Walks the events in seq order, applies ContentSuperseded events, and builds the context window.</summary>
    /// <remarks>
    /// Content-bearing events are mapped to items and added to the working set keyed by seq. A ContentSuperseded
    /// event applies its operations against the working set as left by all prior events. The working set at the
    /// end of the walk becomes the runs of the context window. When a truncation config is wired, the runs are
    /// trimmed after the walk as a view-time filter; nothing is written to the tape.
    /// A content reference that does not resolve is a defect: content is content-addressed and append-only,
    /// so a dangling reference means the store lost content. The node fails rather than skipping it.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the optional truncation config.</param>
    /// <param name="events">The events the filter matched, in append order.</param>
    /// <param name="access">The stream access the node read with, for resolving content.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A completed result carrying the context window, or a failed result naming the content reference that did not resolve or whose inputs are unreadable.</returns>
    protected override async Task<NodeResult> BuildResultAsync(
        INodeContext context,
        IReadOnlyList<EventEnvelope> events,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(TruncationConfig, out TruncationConfig? truncation)
            .GetFirst(StampSeqs, out BoolFlag stampSeqs);

        if (inputReader.Fail is { } fail)
            return fail;

        SupersedeWalk walk = new(context.EventEmitter);
        List<EventEnvelope> inferenceCompleted = [];

        foreach (EventEnvelope envelope in events)
        {
            if (envelope.Type == SemanticEventTypes.InferenceCompleted)
            {
                inferenceCompleted.Add(envelope);
                continue;
            }

            if (envelope.Type == SemanticEventTypes.ContentSuperseded)
            {
                await walk.ApplySupersedeAsync(envelope, access, cancellationToken);
                continue;
            }

            (LlmContextItem? item, NodeResult? mapFailure) = await TryMapEventAsync(envelope, access, cancellationToken);
            if (mapFailure is not null)
                return mapFailure;
            if (item is null)
                continue;

            walk.Add(envelope, item);
        }

        IReadOnlyList<LlmContextRun> runs = walk.BuildRuns();
        if (stampSeqs.Value)
            runs = StampAll(runs);
        if (truncation is not null)
        {
            TruncationTrimmer.TruncationOutcome outcome = TruncationTrimmer.Apply(runs, inferenceCompleted, truncation);
            runs = outcome.Runs;
            if (outcome.Triggered)
                await EmitTruncationAsync(context, outcome, cancellationToken);
        }

        return NodeResult.SetOutputPort(Context, new LlmContext { Runs = runs }).Complete();
    }

    /// <summary>Emits the context truncated event for a trim that fired.</summary>
    /// <remarks>The event is the only trace of the trim on the tape: truncation is a view-time filter and writes no other events. The payload carries what dropped and how full the window is estimated to be, before and after.</remarks>
    /// <param name="context">The node's execution context, the source of the emitter.</param>
    /// <param name="outcome">The trim outcome to report.</param>
    /// <param name="cancellationToken">Cancels the emission.</param>
    private static async Task EmitTruncationAsync(
        INodeContext context,
        TruncationTrimmer.TruncationOutcome outcome,
        CancellationToken cancellationToken)
    {
        Dictionary<string, object?> data = new()
        {
            [EventDataFields.TruncationTrigger] = outcome.TriggerName,
            [EventDataFields.ItemsDropped] = outcome.ItemsDropped,
            [EventDataFields.ImagesDropped] = outcome.ImagesDropped,
            [EventDataFields.TokensBefore] = outcome.TokensBefore,
            [EventDataFields.TokensAfter] = outcome.TokensAfter,
            [EventDataFields.FloorReached] = outcome.FloorReached,
            [EventDataFields.Range] = outcome.Range,
        };

        await context.EventEmitter.EmitAsync(SemanticEventTypes.ContextTruncated, data, null, cancellationToken);
    }

    /// <summary>Resolves one content-bearing event's payload to a context item.</summary>
    /// <remarks>
    /// An event carrying no content resolves to no item. A content reference that does not resolve fails the node.
    /// </remarks>
    /// <param name="envelope">The event to map.</param>
    /// <param name="access">The stream access the node read with, for resolving content.</param>
    /// <param name="cancellationToken">Cancels the content reads.</param>
    /// <returns>The mapped item and no failure, or a failed result naming the content reference that did not resolve.</returns>
    private async Task<(LlmContextItem? Item, NodeResult? Failure)> TryMapEventAsync(
        EventEnvelope envelope,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        if (!TryGetContentInfos(envelope, out IReadOnlyList<ContentInfo> infos))
            return (null, null);

        List<InferenceContentPart> parts = new(infos.Count + 1);
        string? text = null;

        foreach (ContentInfo info in infos)
        {
            ReadOnlyMemory<byte>? content = await access.GetContentAsync(info.ContentRef, cancellationToken);
            if (content is null)
                return (null, NodeResult.Fail(
                    $"Content '{info.ContentRef}' not found; the Event Stream references a content entry that is not in the store."));

            foreach (InferenceContentPart part in PartsFor(info, content.Value))
            {
                if (text is null && part.Entry.Text is { } partText)
                    text = partText;
                parts.Add(part);
            }
        }

        return (MapItem(envelope, parts, text), null);
    }

    /// <summary>Resolves one content entry's bytes to the inference content parts for it.</summary>
    /// <remarks>
    /// An entry with a file name is headed by a <c>[File: name]</c> marker so the model can tell which file a
    /// part came from and where one attachment ends and the next begins; the marker carries the name only,
    /// never a path. A text entry carries the marker inline ahead of its text; a binary entry is preceded by a
    /// marker text part. Entries without a file name pass through as one part.
    /// </remarks>
    /// <param name="info">The content entry's identity and type metadata, as recorded on the envelope.</param>
    /// <param name="bytes">The resolved content bytes.</param>
    /// <returns>The parts for the entry: one for entries without a file name, two for a binary entry with one.</returns>
    private static IEnumerable<InferenceContentPart> PartsFor(ContentInfo info, ReadOnlyMemory<byte> bytes)
    {
        if (info.MediaType == MediaType.Text)
        {
            string decoded = Encoding.UTF8.GetString(bytes.Span);
            string text = info.FileName is { } fileName ? $"[File: {fileName}]\n{decoded}" : decoded;
            yield return new InferenceContentPart
            {
                Kind = InferencePartKind.Content,
                Entry = new ContentEntry { ContentInfo = info, Text = text }
            };
            yield break;
        }

        if (info.FileName is { } name)
            yield return new InferenceContentPart
            {
                Kind = InferencePartKind.Content,
                Entry = ContentEntry.FromText($"[File: {name}]")
            };

        yield return new InferenceContentPart
        {
            Kind = InferencePartKind.Content,
            Entry = new ContentEntry { ContentInfo = info, Bytes = bytes }
        };
    }

    /// <summary>Maps one content-bearing event to a context item.</summary>
    /// <remarks>
    /// Each content entry on the event becomes one content part; text entries carry decoded text and binary
    /// entries carry bytes with their media type and file format. Tool call and tool result items carry their
    /// structured fields (id, name, arguments) in the item's
    /// <see cref="LlmContextItem.Properties"/> bag, read from the event's payload and the first text part, so an
    /// adapter can rebuild the provider's tool-call shape.
    /// </remarks>
    /// <param name="envelope">The event to map.</param>
    /// <param name="parts">The resolved content parts, in the envelope's content order.</param>
    /// <param name="text">The first text part's text, or null when the event carries no text part.</param>
    /// <returns>The context item, or null when the event contributes nothing to the context window.</returns>
    private LlmContextItem? MapItem(EventEnvelope envelope, IReadOnlyList<InferenceContentPart> parts, string? text)
    {
        string? itemType = ItemTypeFor(envelope);
        if (itemType is null)
            return null;

        return new LlmContextItem
        {
            Type = itemType,
            Seq = envelope.Seq is null ? null : (int)envelope.Seq,
            Content = parts,
            LoopIteration = envelope.LoopContext.GetLoopIteration(),
            Properties = ToolProperties(envelope, itemType, text)
        };
    }

    /// <summary>Reads the structured tool fields for a tool call or tool result item.</summary>
    /// <remarks>
    /// The tool call id and name ride the event's payload; the arguments ride the content, which is the
    /// serialized ToolCall record. A field that is absent stays absent rather than being written as null, so
    /// the adapter can tell a missing id from an empty one.
    /// </remarks>
    /// <param name="envelope">The event to read.</param>
    /// <param name="itemType">The mapped item type.</param>
    /// <param name="text">The event's first text part, or null when the event carries no text part.</param>
    /// <returns>The properties bag for a tool item, or null for any other item type.</returns>
    private static IReadOnlyDictionary<string, object?>? ToolProperties(EventEnvelope envelope, string itemType, string? text)
    {
        if (itemType != LlmContextItemTypes.ToolCall && itemType != LlmContextItemTypes.ToolResult)
            return null;

        Dictionary<string, object?> properties = new(StringComparer.Ordinal);

        string? id = ReadEnvelopeDataField(envelope, EventDataFields.ToolCallId);
        if (id is not null)
            properties["tool_call_id"] = id;

        string? name = ReadEnvelopeDataField(envelope, EventDataFields.ToolName);
        if (name is not null)
            properties["tool_name"] = name;

        if (itemType == LlmContextItemTypes.ToolCall && text is not null)
        {
            string? arguments = ReadToolCallArguments(text);
            if (arguments is not null)
                properties["arguments"] = arguments;
        }

        return properties.Count > 0 ? properties : null;
    }

    /// <summary>Reads the arguments out of a serialized ToolCall record.</summary>
    /// <remarks>
    /// The content of a ToolCallRequested event is the serialized ToolCall, whose arguments member is a JSON
    /// string. When the content is not a JSON object, or carries no arguments, the arguments are taken to be
    /// the content itself only when it parses as a JSON object; otherwise null.
    /// </remarks>
    private static string? ReadToolCallArguments(string text)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            if (document.RootElement.TryGetProperty("arguments", out JsonElement arguments))
                return arguments.ValueKind == JsonValueKind.String ? arguments.GetString() : arguments.GetRawText();

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Resolves the conventional item type for a content-bearing event.</summary>
    /// <remarks>
    /// A trigger event contributes only when its trigger key names the chat projection's message input or an
    /// agent instance message; a trigger from any other control or source contributes nothing.
    /// </remarks>
    /// <param name="envelope">The event to resolve.</param>
    /// <returns>The conventional item type, or null when the event contributes nothing to the context window.</returns>
    private static string? ItemTypeFor(EventEnvelope envelope) => envelope.Type switch
    {
        SemanticEventTypes.TriggerInputReceived => UserInputTypeFor(envelope),

        SemanticEventTypes.InferenceContent or SemanticEventTypes.InferencePartial => LlmContextItemTypes.AssistantResponse,

        SemanticEventTypes.ThinkingContent or SemanticEventTypes.ThinkingPartial => LlmContextItemTypes.Thinking,

        SemanticEventTypes.ToolCallRequested => LlmContextItemTypes.ToolCall,

        SemanticEventTypes.ToolCallCompleted => LlmContextItemTypes.ToolResult,

        _ => null
    };

    /// <summary>Resolves the item type for a trigger event from the key its control or caller carried.</summary>
    /// <param name="envelope">The trigger event to resolve.</param>
    /// <returns>The user input item type when the key names the message input or an agent instance message; null otherwise.</returns>
    private static string? UserInputTypeFor(EventEnvelope envelope) =>
        ReadEnvelopeDataField(envelope, EventDataFields.TriggerKey) is TriggerKeys.MessageInput or TriggerKeys.InstanceMessage
            ? LlmContextItemTypes.UserInput
            : null;

    /// <summary>Prepends the seq marker to every item's content text across all runs.</summary>
    /// <remarks>Runs after the walk so the replacement items the walk builds for superseded ranges are stamped too.</remarks>
    /// <param name="runs">The built runs.</param>
    /// <returns>The runs with stamped items.</returns>
    private static IReadOnlyList<LlmContextRun> StampAll(IReadOnlyList<LlmContextRun> runs)
        => [.. runs.Select(run => run with
        {
            Items = run.Items.Select(item => item.Seq is null ? item : StampSeq(item)).ToList()
        })];

    /// <summary>Prepends the seq marker to the item's content text.</summary>
    /// <remarks>
    /// The marker is the outermost prefix, ahead of any file marker, so the model sees the item's identity first.
    /// The first text-bearing part is stamped; an item with no text part gets a marker text part inserted at the
    /// front. Stamping builds a fresh entry for the stamped part, so the entry's reference matches its bytes.
    /// </remarks>
    /// <param name="item">The item to stamp. The item carries its own seq.</param>
    /// <returns>The stamped item.</returns>
    private static LlmContextItem StampSeq(LlmContextItem item)
    {
        string marker = $"[seq: {item.Seq}]";
        List<InferenceContentPart> parts = new(item.Content.Count + 1);
        bool stamped = false;

        foreach (InferenceContentPart part in item.Content)
        {
            if (!stamped && part.Entry.Text is { } text)
            {
                string stampedText = $"{marker} {text}";
                parts.Add(part with
                {
                    Entry = ContentEntry.FromText(stampedText, part.Entry.ContentInfo.FileName)
                });
                stamped = true;
                continue;
            }

            parts.Add(part);
        }

        if (!stamped)
            parts.Insert(0, new InferenceContentPart
            {
                Kind = InferencePartKind.Content,
                Entry = ContentEntry.FromText(marker)
            });

        return item with { Content = parts };
    }
}
