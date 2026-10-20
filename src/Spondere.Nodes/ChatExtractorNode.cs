using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Reads the Event Stream and produces the conversation's Llm Context window.</summary>
/// <remarks>
/// Maps the conversation's content-bearing events onto the conventional item types an adapter understands:
/// user_input, assistant_response, and thinking. The node reads the Event Stream and ignores the content
/// on the activation port, which carries activation only.
/// Tool call and tool result extraction is dormant: no tool node exists yet, so no event supplies those
/// item types.
/// </remarks>
public sealed class ChatExtractorNode : ExtractorBaseNode
{
    /// <summary>The trigger key the chat projection's message input carries.</summary>
    private const string MessageInputTriggerKey = "message-input";

    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation");

    /// <summary>The input port controlling whether thinking items enter the context window.</summary>
    public static readonly InputPort<BoolFlag> IncludeThinking = new("include_thinking", Required: false);

    /// <summary>The input port controlling whether tool call items enter the context window.</summary>
    public static readonly InputPort<BoolFlag> IncludeToolCalls = new("include_tool_calls", Required: false);

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares three input ports, one output port, and the stream-access capability. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Reads the Event Stream and produces the Llm Context window.",
        InputPorts: [Activation.ToDescriptor(), IncludeThinking.ToDescriptor(), IncludeToolCalls.ToDescriptor()],
        OutputPorts: [Context.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>());

    /// <summary>The node author's default values for the inclusion flags.</summary>
    /// <value>Both flags default to true, so an unset flag keeps its item type. The input reader applies the defaults; the node never passes them.</value>
    public override NodeDefaults? Defaults { get; } = NodeDefaults.Create()
        .SetDefault(IncludeThinking, new BoolFlag { Value = true })
        .SetDefault(IncludeToolCalls, new BoolFlag { Value = true })
        .Build();

    /// <summary>Selects the event types to read from the conversation.</summary>
    /// <remarks>
    /// Always reads user input, completed inference, and partial inference. Thinking events are added when
    /// the thinking flag is set; tool call and tool result events are added when the tool flag is set.
    /// </remarks>
    /// <param name="filter">The populated filter.</param>
    /// <returns>Null when the filter is populated, or a failed result when an inclusion flag cannot be read.</returns>
    protected override NodeResult? TryBuildContextFilter(INodeContext context, out EventFilter filter)
    {
        var inputReader = this.ReadInputs(context)
            .Get(IncludeThinking, out BoolFlag includeThinking)
            .Get(IncludeToolCalls, out BoolFlag includeToolCalls);

        if (inputReader.Fail is { } fail)
        {
            filter = null!;
            return fail;
        }

        List<string> eventTypes =
        [
            SemanticEventTypes.TriggerInputReceived,
            SemanticEventTypes.InferenceCompleted,
            SemanticEventTypes.InferencePartial
        ];

        if (includeThinking.Value)
        {
            eventTypes.Add(SemanticEventTypes.ThinkingCompleted);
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

    /// <summary>Maps one content-bearing event to a context item.</summary>
    /// <remarks>
    /// Every chat item type is text. A binary item type, from a future extractor, resolves to the content
    /// part's bytes and media type instead of text; no binary content producer exists yet.
    /// </remarks>
    /// <param name="envelope">The event to map.</param>
    /// <param name="contentRef">The content reference the payload was resolved from.</param>
    /// <param name="content">The resolved content bytes, decoded as UTF-8 text.</param>
    /// <returns>The context item, or null when the event contributes nothing to the context window.</returns>
    protected override LlmContextItem? MapItem(EventEnvelope envelope, string contentRef, ReadOnlyMemory<byte> content)
    {
        string? itemType = ItemTypeFor(envelope);
        if (itemType is null)
            return null;

        return new LlmContextItem
        {
            Type = itemType,
            Seq = (int)(envelope.Seq ?? 0),
            Content = [new ContentPart
            {
                Type = "text",
                Text = Encoding.UTF8.GetString(content.Span),
                ContentRef = contentRef
            }],
            LoopIteration = InnermostIteration(envelope.LoopContext)
        };
    }

    /// <summary>Resolves the conventional item type for a content-bearing event.</summary>
    /// <remarks>
    /// A trigger event contributes only when its trigger key names the chat projection's message input; a
    /// trigger from any other control or source contributes nothing. Tool call and tool result mapping stays
    /// dormant until a tool node exists.
    /// </remarks>
    /// <param name="envelope">The event to resolve.</param>
    /// <returns>The conventional item type, or null when the event contributes nothing to the context window.</returns>
    private static string? ItemTypeFor(EventEnvelope envelope) => envelope.Type switch
    {
        SemanticEventTypes.TriggerInputReceived => UserInputTypeFor(envelope),

        SemanticEventTypes.InferenceCompleted or SemanticEventTypes.InferencePartial => LlmContextItemTypes.AssistantResponse,

        SemanticEventTypes.ThinkingCompleted or SemanticEventTypes.ThinkingPartial => LlmContextItemTypes.Thinking,

        SemanticEventTypes.ToolCallRequested => LlmContextItemTypes.ToolCall,

        SemanticEventTypes.ToolCallCompleted => LlmContextItemTypes.ToolResult,

        _ => null
    };

    /// <summary>Resolves the item type for a trigger event from the key its control carried.</summary>
    /// <param name="envelope">The trigger event to resolve.</param>
    /// <returns>The user input item type when the key names the message input; null otherwise.</returns>
    private static string? UserInputTypeFor(EventEnvelope envelope) =>
        ReadTriggerKey(envelope) == MessageInputTriggerKey
            ? LlmContextItemTypes.UserInput
            : null;
}
