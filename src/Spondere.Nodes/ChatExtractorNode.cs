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

// Chat extractor. Maps the conversation's content-bearing events onto
// the conventional item types the adapter understands: user_input,
// assistant_response, thinking. Reads the Event Stream; ignores the activation
// port's content. Tool call/result extraction is dormant - no tool nodes exist.
public sealed class ChatExtractorNode : ExtractorBaseNode
{
    public static readonly InputPort<ActivationSignal> Activation = new("activation");
    public static readonly InputPort<BoolFlag> IncludeThinking = new("include_thinking", Required: false);
    public static readonly InputPort<BoolFlag> IncludeToolCalls = new("include_tool_calls", Required: false);

    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Reads the Event Stream and produces the Llm Context window.",
        InputPorts: [Activation.ToDescriptor(), IncludeThinking.ToDescriptor(), IncludeToolCalls.ToDescriptor()],
        OutputPorts: [Context.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>());

    // Opt-out: a flag left unset keeps its item type (node defaults). The
    // reader applies these defaults for the flags; the node never passes them.
    public override NodeDefaults? Defaults { get; } = NodeDefaults.Create()
        .SetDefault(IncludeThinking, new BoolFlag { Value = true })
        .SetDefault(IncludeToolCalls, new BoolFlag { Value = true })
        .Build();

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
            SemanticEventTypes.UserInputReceived,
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

    // Chat item types are all text. Binary item types (image/audio/video, from a
    // future extractor) resolve to ContentPart.Bytes + MediaType instead of Text;
    // no binary content producer exists yet.
    protected override LlmContextItem? MapItem(EventEnvelope envelope, string contentRef, ReadOnlyMemory<byte> content)
    {
        string? itemType = ItemTypeFor(envelope.Type);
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

    // The conventional item type for a content-bearing event type, or null when
    // the event contributes nothing to the context window. Tool call/result
    // mapping is dormant until tool nodes exist.
    private static string? ItemTypeFor(string eventType) => eventType switch
    {
        SemanticEventTypes.UserInputReceived => LlmContextItemTypes.UserInput,

        SemanticEventTypes.InferenceCompleted or SemanticEventTypes.InferencePartial => LlmContextItemTypes.AssistantResponse,

        SemanticEventTypes.ThinkingCompleted or SemanticEventTypes.ThinkingPartial => LlmContextItemTypes.Thinking,

        SemanticEventTypes.ToolCallRequested => LlmContextItemTypes.ToolCall,

        SemanticEventTypes.ToolCallCompleted => LlmContextItemTypes.ToolResult,

        _ => null
    };
}
